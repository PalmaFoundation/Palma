// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Palma / Innvt contributors.

using System.Security.Cryptography;
using System.Text;
using Innvt.Framework.Contracts.Onboarding;
using Microsoft.Data.Sqlite;
using Palma.Core.Domain;
#if !INNVT_FRAMEWORK_OPENSOURCE
using Innvt.Framework.Abstractions.Onboarding;
using Innvt.Framework.Abstractions.Security;
#endif

namespace Palma.Infrastructure.Storage;

/// <summary>
/// Shared SQLCipher 4.19.0 encrypted snapshot export, WAL-free <c>journal_mode=DELETE</c>
/// normalization, read-only <c>PRAGMA integrity_check(1)</c> + key-fingerprint verification,
/// and atomic verified restore core used by both LocalSource (<see cref="IBackupSnapshotTransferAdapter"/>)
/// and OpenSource (<see cref="IInnvtContractBackupSnapshotTransferAdapter"/>) Wave 38 migration adapters.
/// </summary>
public static class PalmaSqlCipherBackupEngine
{
    public const string VaultDatabaseFileName = "palma-family.db";
    public const string MasterKeyAccountName = "palma-master-kek-v1";
    public const long MinimumEstimatedSnapshotBytes = 64L * 1024L;

    /// <summary>
    /// Derives a deterministic, non-reversible SHA-256 key fingerprint from a 32-byte SQLCipher
    /// master key so backup manifests verify key continuity without ever persisting raw key bytes.
    /// </summary>
    public static string ComputeKeyFingerprintSha256(ReadOnlySpan<byte> masterKey32)
    {
        if (masterKey32.Length != 32)
        {
            throw new ArgumentException("SQLCipher master key must be exactly 32 bytes (256-bit).", nameof(masterKey32));
        }

        var hexKey = Convert.ToHexStringLower(masterKey32);
        return ComputeKeyFingerprintFromHex(hexKey);
    }

    public static string ComputeKeyFingerprintFromPassphrase(string passphrase)
    {
        var key = PalmaVaultStore.DeriveVaultKeyBytes(passphrase);
        try
        {
            return ComputeKeyFingerprintSha256(key);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    internal static string ComputeKeyFingerprintFromHex(string hexKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hexKey);
        var material = Encoding.UTF8.GetBytes($"palma-key-fp-v1:{hexKey.Trim().ToLowerInvariant()}");
        try
        {
            return Convert.ToHexStringLower(SHA256.HashData(material));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(material);
        }
    }

    public static Task<long> EstimateBackupSizeBytesAsync(
        string liveVaultDirectory,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(liveVaultDirectory);

        var dbPath = Path.Combine(liveVaultDirectory, VaultDatabaseFileName);
        long total = 0;
        if (File.Exists(dbPath))
        {
            total += new FileInfo(dbPath).Length;
        }

        var walPath = dbPath + "-wal";
        if (File.Exists(walPath))
        {
            total += new FileInfo(walPath).Length;
        }

        return Task.FromResult(Math.Max(total, MinimumEstimatedSnapshotBytes));
    }

    /// <summary>
    /// Checkpoints the live encrypted SQLCipher vault, produces a transactionally consistent
    /// encrypted copy inside <paramref name="stagingDirectory"/> via SQLite online backup API,
    /// normalizes the staged copy strictly to <c>PRAGMA journal_mode = DELETE</c> (zero <c>-wal</c>/<c>-shm</c>
    /// sidecars), and verifies <c>PRAGMA integrity_check(1) == "ok"</c> before returning.
    /// </summary>
    public static async Task ExportConsistentEncryptedSnapshotAsync(
        string liveVaultDirectory,
        string stagingDirectory,
        byte[] masterKey32,
        string appVersion,
        Func<FamilyTreeGraph>? seedGraphSupplier,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(liveVaultDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(stagingDirectory);
        if (masterKey32 is null || masterKey32.Length != 32)
        {
            throw new ArgumentException("SQLCipher master key must be exactly 32 bytes (256-bit).", nameof(masterKey32));
        }

        PalmaSqlCipherRuntime.EnsureInitialized();
        Directory.CreateDirectory(liveVaultDirectory);
        Directory.CreateDirectory(stagingDirectory);

        var liveDbPath = Path.Combine(liveVaultDirectory, VaultDatabaseFileName);
        if (!File.Exists(liveDbPath))
        {
            var initialVault = PalmaVaultStore.FromMasterKey(
                liveDbPath,
                masterKey32,
                currentAppVersion: appVersion);
            await initialVault.InitializeAsync(cancellationToken).ConfigureAwait(false);
            if (seedGraphSupplier?.Invoke() is { } seedGraph)
            {
                foreach (var member in seedGraph.Members)
                {
                    await initialVault.UpsertMemberAsync(member, cancellationToken).ConfigureAwait(false);
                }

                foreach (var edge in seedGraph.Edges)
                {
                    await initialVault.UpsertEdgeAsync(edge, cancellationToken).ConfigureAwait(false);
                }

                foreach (var vital in seedGraph.VitalRecords)
                {
                    await initialVault.UpsertVitalRecordAsync(vital, cancellationToken).ConfigureAwait(false);
                }

                foreach (var story in seedGraph.OralStories)
                {
                    await initialVault.UpsertOralStoryAsync(story, cancellationToken).ConfigureAwait(false);
                }

                foreach (var gathering in seedGraph.Gatherings)
                {
                    await initialVault.UpsertGatheringAsync(gathering, cancellationToken).ConfigureAwait(false);
                }
            }
        }

        var hexKey = Convert.ToHexStringLower(masterKey32);
        var stagedDbPath = Path.Combine(stagingDirectory, VaultDatabaseFileName);
        DeleteIfExists(stagedDbPath);
        DeleteIfExists(stagedDbPath + "-wal");
        DeleteIfExists(stagedDbPath + "-shm");
        DeleteIfExists(stagedDbPath + "-journal");

        var liveCsb = new SqliteConnectionStringBuilder
        {
            DataSource = liveDbPath,
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false,
        };
        var destCsb = new SqliteConnectionStringBuilder
        {
            DataSource = stagedDbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        };

        await using (var liveConn = new SqliteConnection(liveCsb.ToString()))
        await using (var destConn = new SqliteConnection(destCsb.ToString()))
        {
            await liveConn.OpenAsync(cancellationToken).ConfigureAwait(false);
            await ApplySqlCipherKeyAsync(liveConn, hexKey, cancellationToken).ConfigureAwait(false);

            // Flush any pending WAL frames on the live encrypted vault before online backup.
            await using (var ckpt = liveConn.CreateCommand())
            {
                ckpt.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
                await ckpt.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await destConn.OpenAsync(cancellationToken).ConfigureAwait(false);
            await ApplySqlCipherKeyAsync(destConn, hexKey, cancellationToken).ConfigureAwait(false);
            await using (var preMode = destConn.CreateCommand())
            {
                preMode.CommandText = "PRAGMA journal_mode = DELETE;";
                _ = await preMode.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            }

            // Transactionally consistent SQLCipher page-level backup.
            liveConn.BackupDatabase(destConn);

            // CRITICAL: sqlite3_backup copies header bytes 18/19 (which carry WAL=2 if live DB used WAL).
            // Explicitly normalize the staged backup to DELETE rollback mode so zero -wal/-shm sidecars exist!
            await using (var postMode = destConn.CreateCommand())
            {
                postMode.CommandText = "PRAGMA journal_mode = DELETE;";
                var mode = (await postMode.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string)?.Trim();
                if (!string.Equals(mode, "delete", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"Staged backup could not be normalized to journal_mode=DELETE (actual: '{mode ?? "null"}').");
                }
            }

            await using (var integrity = destConn.CreateCommand())
            {
                integrity.CommandText = "PRAGMA integrity_check(1);";
                var check = (await integrity.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string)?.Trim();
                if (!string.Equals(check, "ok", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"Staged encrypted backup failed PRAGMA integrity_check(1): '{check ?? "null"}'.");
                }
            }
        }

        SqliteConnection.ClearAllPools();

        // Guarantee zero WAL/SHM/journal sidecar files inside staging directory.
        DeleteIfExists(stagedDbPath + "-wal");
        DeleteIfExists(stagedDbPath + "-shm");
        DeleteIfExists(stagedDbPath + "-journal");

        if (!OperatingSystem.IsWindows() && File.Exists(stagedDbPath))
        {
            File.SetUnixFileMode(stagedDbPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    /// <summary>
    /// Opens an encrypted backup artifact strictly read-only (<see cref="SqliteOpenMode.ReadOnly"/>,
    /// <c>Pooling=false</c>) to verify key-fingerprint continuity, WAL-free journal normalization,
    /// and SQLCipher <c>PRAGMA integrity_check(1) == "ok"</c> without mutating or creating sidecars.
    /// </summary>
    public static async Task<bool> VerifyEncryptedBackupFileAsync(
        string backupFilePath,
        string expectedKeyFingerprintSha256,
        byte[] masterKey32,
        PalmaPqcBackupService? pqcBackupService,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(backupFilePath)
            || string.IsNullOrWhiteSpace(expectedKeyFingerprintSha256)
            || !File.Exists(backupFilePath)
            || masterKey32 is null
            || masterKey32.Length != 32)
        {
            return false;
        }

        var actualFingerprint = ComputeKeyFingerprintSha256(masterKey32);
        if (!string.Equals(actualFingerprint, expectedKeyFingerprintSha256.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (backupFilePath.EndsWith(".innvtke1.json", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var raw = await File.ReadAllTextAsync(backupFilePath, cancellationToken).ConfigureAwait(false);
                var archive = PalmaPqcBackupService.DeserializeArchive(raw);
                if (!string.Equals(archive.EnvelopeFormat, PalmaPqcBackupService.EnvelopeFormat, StringComparison.Ordinal)
                    || !string.Equals(archive.SignatureContext, PalmaPqcBackupService.SignatureContext, StringComparison.Ordinal))
                {
                    return false;
                }

                var envelope = Convert.FromBase64String(archive.EnvelopeBase64);
                var crypto = (pqcBackupService ?? new PalmaPqcBackupService()).CryptoProvider;
                var sha512 = Convert.ToHexStringLower(crypto.HashSha512(envelope));
                return string.Equals(sha512, archive.CiphertextSha512Hex, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        if (!backupFilePath.EndsWith(".db", StringComparison.OrdinalIgnoreCase))
        {
            return new FileInfo(backupFilePath).Length > 0;
        }

        try
        {
            PalmaSqlCipherRuntime.EnsureInitialized();
            var hexKey = Convert.ToHexStringLower(masterKey32);
            var csb = new SqliteConnectionStringBuilder
            {
                DataSource = backupFilePath,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false,
            };

            await using var conn = new SqliteConnection(csb.ToString());
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
            await ApplySqlCipherKeyAsync(conn, hexKey, cancellationToken).ConfigureAwait(false);

            await using (var modeCmd = conn.CreateCommand())
            {
                modeCmd.CommandText = "PRAGMA journal_mode;";
                var mode = (await modeCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string)?.Trim();
                if (string.Equals(mode, "wal", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            await using (var integrityCmd = conn.CreateCommand())
            {
                integrityCmd.CommandText = "PRAGMA integrity_check(1);";
                var check = (await integrityCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string)?.Trim();
                if (!string.Equals(check, "ok", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            await using (var schemaCmd = conn.CreateCommand())
            {
                schemaCmd.CommandText = "SELECT count(*) FROM sqlite_master;";
                _ = await schemaCmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            }

            return true;
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// Verifies an existing backup's key fingerprint and SQLCipher integrity before atomically
    /// replacing <c>liveVaultDirectory/palma-family.db</c> and scrubbing stale WAL/SHM sidecars.
    /// </summary>
    public static async Task RestoreVerifiedBackupAsync(
        string sourceDirectory,
        string liveVaultDirectory,
        string manifestKeyFingerprintSha256,
        IEnumerable<string> manifestRelativePaths,
        byte[] masterKey32,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(liveVaultDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(manifestKeyFingerprintSha256);
        ArgumentNullException.ThrowIfNull(manifestRelativePaths);

        var actualFingerprint = ComputeKeyFingerprintSha256(masterKey32);
        if (!string.Equals(actualFingerprint, manifestKeyFingerprintSha256.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Backup key fingerprint does not match the active Palma vault key.");
        }

        var dbRelative = manifestRelativePaths.FirstOrDefault(static p =>
            p.EndsWith(".db", StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrWhiteSpace(dbRelative))
        {
            throw new InvalidDataException("Backup manifest does not contain an encrypted Palma SQLCipher database.");
        }

        var sourceDbPath = Path.Combine(sourceDirectory, dbRelative);
        var intact = await VerifyEncryptedBackupFileAsync(
            sourceDbPath,
            manifestKeyFingerprintSha256,
            masterKey32,
            pqcBackupService: null,
            cancellationToken).ConfigureAwait(false);
        if (!intact)
        {
            throw new InvalidDataException("Selected encrypted backup failed read-only SQLCipher integrity verification.");
        }

        Directory.CreateDirectory(liveVaultDirectory);
        var liveDbPath = Path.Combine(liveVaultDirectory, VaultDatabaseFileName);
        var tmpPath = Path.Combine(liveVaultDirectory, $".{VaultDatabaseFileName}.{Guid.NewGuid():N}.restore.tmp");

        try
        {
            await using (var src = new FileStream(sourceDbPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.SequentialScan))
            await using (var dst = new FileStream(tmpPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.WriteThrough))
            {
                await src.CopyToAsync(dst, cancellationToken).ConfigureAwait(false);
                await dst.FlushAsync(cancellationToken).ConfigureAwait(false);
                dst.Flush(flushToDisk: true);
            }

            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(tmpPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }

            SqliteConnection.ClearAllPools();
            DeleteIfExists(liveDbPath + "-wal");
            DeleteIfExists(liveDbPath + "-shm");
            DeleteIfExists(liveDbPath + "-journal");
            File.Move(tmpPath, liveDbPath, overwrite: true);

            var postRestoreValid = await VerifyEncryptedBackupFileAsync(
                liveDbPath,
                manifestKeyFingerprintSha256,
                masterKey32,
                pqcBackupService: null,
                cancellationToken).ConfigureAwait(false);
            if (!postRestoreValid)
            {
                throw new InvalidDataException("Restored live Palma SQLCipher vault failed post-restore integrity verification.");
            }
        }
        finally
        {
            DeleteIfExists(tmpPath);
        }
    }

    private static async Task ApplySqlCipherKeyAsync(
        SqliteConnection conn,
        string hexKey,
        CancellationToken cancellationToken)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"PRAGMA key = \"x'{hexKey}'\"; PRAGMA cipher_memory_security = ON;";
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}

#if !INNVT_FRAMEWORK_OPENSOURCE
/// <summary>
/// Palma LocalSource <see cref="IBackupSnapshotTransferAdapter"/> powering Innvt Framework Wave 38
/// live Settings backup destination switching with consistent WAL-free encrypted SQLCipher snapshots,
/// read-only <c>PRAGMA integrity_check(1)</c>, key-fingerprint continuity, and verified restore.
/// </summary>
public sealed class PalmaBackupSnapshotTransferAdapter : IBackupSnapshotTransferAdapter
{
    private readonly Func<byte[]> _masterKeyFactory;
    private readonly Func<FamilyTreeGraph>? _seedGraphSupplier;
    private readonly PalmaPqcBackupService? _pqcBackupService;

    public PalmaBackupSnapshotTransferAdapter(
        Func<byte[]> masterKeyFactory,
        Func<FamilyTreeGraph>? seedGraphSupplier = null,
        PalmaPqcBackupService? pqcBackupService = null)
    {
        ArgumentNullException.ThrowIfNull(masterKeyFactory);
        _masterKeyFactory = masterKeyFactory;
        _seedGraphSupplier = seedGraphSupplier;
        _pqcBackupService = pqcBackupService;
    }

    public static PalmaBackupSnapshotTransferAdapter FromPassphrase(
        string passphrase,
        Func<FamilyTreeGraph>? seedGraphSupplier = null,
        PalmaPqcBackupService? pqcBackupService = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passphrase);
        return new PalmaBackupSnapshotTransferAdapter(
            () => PalmaVaultStore.DeriveVaultKeyBytes(passphrase),
            seedGraphSupplier,
            pqcBackupService);
    }

    public static PalmaBackupSnapshotTransferAdapter FromVaultCustody(
        string liveVaultDirectory,
        Func<FamilyTreeGraph>? seedGraphSupplier = null,
        PalmaPqcBackupService? pqcBackupService = null,
        ICustodyTransferMasterKeyProvider? primaryOsProvider = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(liveVaultDirectory);
        var normalizedVault = Path.GetFullPath(liveVaultDirectory);
        return new PalmaBackupSnapshotTransferAdapter(
            () => ResolveMasterKeyFromCustody(normalizedVault, primaryOsProvider),
            seedGraphSupplier,
            pqcBackupService);
    }

    public string ComputeActiveKeyFingerprintSha256()
    {
        var key = _masterKeyFactory();
        try
        {
            return PalmaSqlCipherBackupEngine.ComputeKeyFingerprintSha256(key);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    public Task<long> EstimateBackupSizeBytesAsync(string liveVaultDirectory, CancellationToken cancellationToken) =>
        PalmaSqlCipherBackupEngine.EstimateBackupSizeBytesAsync(liveVaultDirectory, cancellationToken);

    public async Task ExportConsistentBackupSnapshotAsync(
        string liveVaultDirectory,
        string stagingDirectory,
        InnvtBackupMigrationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = _masterKeyFactory();
        try
        {
            await PalmaSqlCipherBackupEngine.ExportConsistentEncryptedSnapshotAsync(
                liveVaultDirectory,
                stagingDirectory,
                key,
                request.AppVersion,
                _seedGraphSupplier,
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    public async Task<bool> VerifyEncryptedBackupFileAsync(
        string backupFilePath,
        string expectedKeyFingerprintSha256,
        CancellationToken cancellationToken)
    {
        var key = _masterKeyFactory();
        try
        {
            return await PalmaSqlCipherBackupEngine.VerifyEncryptedBackupFileAsync(
                backupFilePath,
                expectedKeyFingerprintSha256,
                key,
                _pqcBackupService,
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    public async Task RestoreVerifiedBackupAsync(
        string sourceDirectory,
        string liveVaultDirectory,
        InnvtBackupArchiveManifest manifest,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var key = _masterKeyFactory();
        try
        {
            await PalmaSqlCipherBackupEngine.RestoreVerifiedBackupAsync(
                sourceDirectory,
                liveVaultDirectory,
                manifest.KeyFingerprintSha256,
                manifest.Files.Select(static f => f.RelativePath),
                key,
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private static byte[] ResolveMasterKeyFromCustody(
        string liveVaultDirectory,
        ICustodyTransferMasterKeyProvider? primaryOsProvider)
    {
        Directory.CreateDirectory(liveVaultDirectory);
        var provider = PalmaVaultStore.CreateMasterKeyProviderWithCustodyUpgrade(liveVaultDirectory, primaryOsProvider);
        using var outcome = provider.GetOrCreateMasterKey(
            PalmaOnboardingBackupCoordinator.CanonicalBackupIdentity,
            PalmaSqlCipherBackupEngine.MasterKeyAccountName);
        if (!outcome.IsSucceeded)
        {
            throw new InvalidOperationException($"Could not resolve Palma vault master key ({outcome.Status}).");
        }

        var buffer = new byte[MasterKeyOutcome.ExpectedMasterKeyBytes];
        outcome.CopyKeyTo(buffer);
        return buffer;
    }
}
#endif

/// <summary>
/// Apache-2.0 OpenSource contract parity <see cref="IInnvtContractBackupSnapshotTransferAdapter"/>
/// delegating directly to <see cref="PalmaSqlCipherBackupEngine"/> for hermetic
/// <see cref="InnvtContractBackupDestinationMigrationCoordinator"/> verification.
/// </summary>
public sealed class PalmaContractBackupSnapshotTransferAdapter : IInnvtContractBackupSnapshotTransferAdapter
{
    private readonly Func<byte[]> _masterKeyFactory;
    private readonly Func<FamilyTreeGraph>? _seedGraphSupplier;
    private readonly PalmaPqcBackupService? _pqcBackupService;

    public PalmaContractBackupSnapshotTransferAdapter(
        Func<byte[]> masterKeyFactory,
        Func<FamilyTreeGraph>? seedGraphSupplier = null,
        PalmaPqcBackupService? pqcBackupService = null)
    {
        ArgumentNullException.ThrowIfNull(masterKeyFactory);
        _masterKeyFactory = masterKeyFactory;
        _seedGraphSupplier = seedGraphSupplier;
        _pqcBackupService = pqcBackupService;
    }

    public static PalmaContractBackupSnapshotTransferAdapter FromPassphrase(
        string passphrase,
        Func<FamilyTreeGraph>? seedGraphSupplier = null,
        PalmaPqcBackupService? pqcBackupService = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passphrase);
        return new PalmaContractBackupSnapshotTransferAdapter(
            () => PalmaVaultStore.DeriveVaultKeyBytes(passphrase),
            seedGraphSupplier,
            pqcBackupService);
    }

    public string ComputeActiveKeyFingerprintSha256()
    {
        var key = _masterKeyFactory();
        try
        {
            return PalmaSqlCipherBackupEngine.ComputeKeyFingerprintSha256(key);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    public Task<long> EstimateBackupSizeBytesAsync(string liveVaultDirectory, CancellationToken cancellationToken) =>
        PalmaSqlCipherBackupEngine.EstimateBackupSizeBytesAsync(liveVaultDirectory, cancellationToken);

    public async Task ExportConsistentBackupSnapshotAsync(
        string liveVaultDirectory,
        string stagingDirectory,
        InnvtContractBackupMigrationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = _masterKeyFactory();
        try
        {
            await PalmaSqlCipherBackupEngine.ExportConsistentEncryptedSnapshotAsync(
                liveVaultDirectory,
                stagingDirectory,
                key,
                request.AppVersion,
                _seedGraphSupplier,
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    public async Task<bool> VerifyEncryptedBackupFileAsync(
        string backupFilePath,
        string expectedKeyFingerprintSha256,
        CancellationToken cancellationToken)
    {
        var key = _masterKeyFactory();
        try
        {
            return await PalmaSqlCipherBackupEngine.VerifyEncryptedBackupFileAsync(
                backupFilePath,
                expectedKeyFingerprintSha256,
                key,
                _pqcBackupService,
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    public async Task RestoreVerifiedBackupAsync(
        string sourceDirectory,
        string liveVaultDirectory,
        InnvtContractBackupArchiveManifest manifest,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var key = _masterKeyFactory();
        try
        {
            await PalmaSqlCipherBackupEngine.RestoreVerifiedBackupAsync(
                sourceDirectory,
                liveVaultDirectory,
                manifest.KeyFingerprintSha256,
                manifest.Files.Select(static f => f.RelativePath),
                key,
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }
}
