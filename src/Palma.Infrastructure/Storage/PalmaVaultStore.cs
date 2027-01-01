// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using System.Collections.Immutable;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Palma.Core.Contracts;
using Palma.Core.Domain;

#if INNVT_FRAMEWORK_OPENSOURCE
using Innvt.Framework.Contracts.Storage;
using MigrationOptions = Innvt.Framework.Contracts.Storage.InnvtContractDatabaseMigrationOptions;
using MigrationOutcome = Innvt.Framework.Contracts.Storage.InnvtContractMigrationOutcome;
using MigrationReport = Innvt.Framework.Contracts.Storage.InnvtContractDatabaseMigrationReport;
using MigrationRunner = Innvt.Framework.Contracts.Storage.InnvtContractDatabaseMigrationRunner;
using MigrationSnapshotGuard = Innvt.Framework.Contracts.Storage.InnvtContractDatabaseMigrationSnapshotGuard;
using RekeyCoordinator = Innvt.Framework.Contracts.Storage.InnvtContractDatabaseRekeyCoordinator;
using IDatabaseMigration = Innvt.Framework.Contracts.Storage.IInnvtContractDatabaseMigration;
using SqlMigration = Innvt.Framework.Contracts.Storage.InnvtContractSqlMigration;
#else
using Innvt.Framework.Abstractions.Lifecycle;
using Innvt.Framework.Abstractions.Security;
using Innvt.Framework.Core.Protection;
using Innvt.Framework.Core.Recovery;
using MigrationOptions = Innvt.Framework.Abstractions.Lifecycle.InnvtDatabaseMigrationOptions;
using MigrationOutcome = Innvt.Framework.Abstractions.Lifecycle.InnvtMigrationOutcome;
using MigrationReport = Innvt.Framework.Abstractions.Lifecycle.InnvtDatabaseMigrationReport;
using MigrationRunner = Innvt.Framework.Core.Recovery.InnvtDatabaseMigrationRunner;
using MigrationSnapshotGuard = Innvt.Framework.Core.Recovery.InnvtDatabaseMigrationSnapshotGuard;
using RekeyCoordinator = Innvt.Framework.Core.Recovery.InnvtDatabaseRekeyCoordinator;
using IDatabaseMigration = Innvt.Framework.Abstractions.Lifecycle.IInnvtDatabaseMigration;
using SqlMigration = Innvt.Framework.Abstractions.Lifecycle.InnvtSqlMigration;
#endif

namespace Palma.Infrastructure.Storage;

/// <summary>
/// Exception raised by <see cref="PalmaVaultStore.InitializeAsync"/> when automatic zero-loss
/// schema upgrade detects a downgrade, checksum mismatch, integrity failure, or rolls back to a
/// pre-migration safety snapshot. Carries the full <see cref="Report"/> for calm startup recovery.
/// </summary>
public sealed class PalmaVaultMigrationException : InvalidOperationException
{
    public PalmaVaultMigrationException(MigrationReport report)
        : base(report?.DiagnosticMessage ?? $"Palma vault migration stopped with outcome {report?.Outcome}.")
    {
        ArgumentNullException.ThrowIfNull(report);
        Report = report;
    }

    public MigrationReport Report { get; }
}

/// <summary>
/// Local-first AES-256 SQLCipher encrypted Family Heritage Vault persisting multi-generational
/// members, kinship edges, verified [T] vital records, [A] oral stories, gatherings,
/// Unicode/Indic FTS5 full-text search index, Elder/accessibility preferences, and Wave 35
/// automatic zero-loss schema migrations &amp; snapshot-protected re-keying.
/// </summary>
public sealed class PalmaVaultStore : IPalmaVaultStore
{
    public const string ApplicationId = "com.palma.app";
    public const string DefaultAppVersion = "0.1.0";
    public const int CurrentSchemaVersion = 2;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly string _databasePath;
    private readonly string _snapshotDirectory;
    private readonly string _currentAppVersion;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string _hexKey;
    private bool _schemaReady;

    public PalmaVaultStore(
        string databasePath,
        string passphrase,
        string? snapshotDirectory = null,
        string? currentAppVersion = null)
        : this(
            databasePath,
            DeriveVaultKeyBytes(passphrase),
            snapshotDirectory,
            currentAppVersion)
    {
    }

    private PalmaVaultStore(
        string databasePath,
        byte[] rawKey32,
        string? snapshotDirectory,
        string? currentAppVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        if (rawKey32.Length != 32)
        {
            throw new ArgumentException("SQLCipher vault key must be exactly 32 bytes (256-bit).", nameof(rawKey32));
        }

        try
        {
            _databasePath = Path.GetFullPath(databasePath);
            var parentDir = Path.GetDirectoryName(_databasePath)
                ?? throw new ArgumentException("Database path must include a parent directory.", nameof(databasePath));
            _snapshotDirectory = string.IsNullOrWhiteSpace(snapshotDirectory)
                ? Path.Combine(parentDir, MigrationSnapshotGuard.DefaultSnapshotFolderName)
                : Path.TrimEndingDirectorySeparator(Path.GetFullPath(snapshotDirectory));
            _currentAppVersion = string.IsNullOrWhiteSpace(currentAppVersion)
                ? DefaultAppVersion
                : currentAppVersion.Trim();
            _hexKey = Convert.ToHexStringLower(rawKey32);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(rawKey32);
        }
    }

    /// <summary>
    /// Creates a <see cref="PalmaVaultStore"/> keyed directly from a 256-bit Master KEK (e.g. from
    /// <see cref="CustodyUpgradeMasterKeyProvider"/> across ad-hoc → Team-ID signed updates).
    /// </summary>
    public static PalmaVaultStore FromMasterKey(
        string databasePath,
        ReadOnlySpan<byte> masterKey32,
        string? snapshotDirectory = null,
        string? currentAppVersion = null)
    {
        if (masterKey32.Length != 32)
        {
            throw new ArgumentException("Master key must be exactly 32 bytes (256-bit).", nameof(masterKey32));
        }

        return new PalmaVaultStore(databasePath, masterKey32.ToArray(), snapshotDirectory, currentAppVersion);
    }

    public static byte[] DeriveVaultKeyBytes(string passphrase)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passphrase);
        return SHA256.HashData(Encoding.UTF8.GetBytes($"palma-family-vault-v1:{passphrase}"));
    }

#if !INNVT_FRAMEWORK_OPENSOURCE
    /// <summary>
    /// Builds Palma's key custody provider with Wave 35 <see cref="CustodyUpgradeMasterKeyProvider"/>
    /// continuity so existing <c>0600</c> local keys transparently transfer to OS custody (e.g. Apple
    /// Team-ID Data Protection Keychain) without breaking encrypted vaults or requiring re-onboarding.
    /// </summary>
    public static IMasterKeyProvider CreateMasterKeyProviderWithCustodyUpgrade(
        string vaultDirectory,
        ICustodyTransferMasterKeyProvider? primaryOsProvider = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(vaultDirectory);
        var localProvider = new Local0600MasterKeyProvider(
            vaultDirectory,
            InnvtSecureStorageCustodyMode.MacOsAdHocLocal0600);
        return primaryOsProvider is null
            ? localProvider
            : new CustodyUpgradeMasterKeyProvider(primaryOsProvider, localProvider, vaultDirectory);
    }
#endif

    public string DatabasePath => _databasePath;
    public string SnapshotDirectory => _snapshotDirectory;
    public MigrationReport? LastMigrationReport { get; private set; }

    /// <summary>
    /// Ordered deterministic forward schema migrations for Palma's encrypted SQLCipher family vault.
    /// </summary>
    public static IReadOnlyList<IDatabaseMigration> CreateCanonicalMigrations() =>
    [
        new SqlMigration(
            targetVersion: 1,
            name: "palma_core_schema_v1",
            description: "Core encrypted family members, kinship edges, vital records, oral stories, gatherings, FTS5 index, and settings.",
            sqlScript: """
                CREATE TABLE IF NOT EXISTS family_members (
                    member_id TEXT PRIMARY KEY NOT NULL,
                    full_name_latin TEXT NOT NULL,
                    ancestral_house TEXT NOT NULL,
                    is_living INTEGER NOT NULL,
                    consent_status INTEGER NOT NULL,
                    payload_json TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS kinship_edges (
                    edge_id TEXT PRIMARY KEY NOT NULL,
                    from_member_id TEXT NOT NULL,
                    to_member_id TEXT NOT NULL,
                    edge_kind INTEGER NOT NULL,
                    payload_json TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS vital_records (
                    record_id TEXT PRIMARY KEY NOT NULL,
                    member_id TEXT NOT NULL,
                    trust_ring INTEGER NOT NULL,
                    payload_json TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS oral_stories (
                    story_id TEXT PRIMARY KEY NOT NULL,
                    storyteller_member_id TEXT NOT NULL,
                    source_lang TEXT NOT NULL,
                    recorded_at_utc TEXT NOT NULL,
                    payload_json TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS family_gatherings (
                    gathering_id TEXT PRIMARY KEY NOT NULL,
                    title TEXT NOT NULL,
                    start_utc TEXT NOT NULL,
                    payload_json TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS family_memory_index (
                    item_id TEXT PRIMARY KEY NOT NULL,
                    primary_badge TEXT NOT NULL,
                    trust_badge TEXT NOT NULL,
                    meta_right TEXT NOT NULL,
                    title TEXT NOT NULL,
                    subtitle TEXT NOT NULL,
                    trust_ring INTEGER NOT NULL,
                    updated_at_utc TEXT NOT NULL
                );

                CREATE VIRTUAL TABLE IF NOT EXISTS family_memories_fts USING fts5(
                    item_id UNINDEXED,
                    title,
                    primary_badge,
                    body_text
                );

                CREATE TABLE IF NOT EXISTS family_settings (
                    setting_key TEXT PRIMARY KEY NOT NULL,
                    payload_json TEXT NOT NULL
                );
                """),
        new SqlMigration(
            targetVersion: 2,
            name: "palma_recovery_metadata_v2",
            description: "Zero-loss migration and backup recovery checkpoint journal table.",
            sqlScript: """
                CREATE TABLE IF NOT EXISTS family_recovery_journal (
                    event_id TEXT PRIMARY KEY NOT NULL,
                    event_kind TEXT NOT NULL,
                    schema_version INTEGER NOT NULL,
                    app_version TEXT NOT NULL,
                    snapshot_sha384 TEXT,
                    recorded_at_utc TEXT NOT NULL
                );
                """),
    ];

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        var report = await MigrateAsync(CreateCanonicalMigrations(), ct: ct).ConfigureAwait(false);
        if (report.Outcome is not (MigrationOutcome.Migrated or MigrationOutcome.UpToDate))
        {
            throw new PalmaVaultMigrationException(report);
        }
    }

    /// <summary>
    /// Executes Wave 35/36 automatic zero-loss forward schema migrations via Innvt Framework's shared
    /// migration runner: downgrade protection first, historical SHA-384 checksum validation,
    /// <c>PRAGMA wal_checkpoint(TRUNCATE)</c>, pre/post <c>PRAGMA integrity_check(1)</c>, automatic
    /// rollback/restore on failure, and zero-garbage cleanup (<c>DeleteTemporarySnapshotAfterVerifiedSuccess = true</c>)
    /// immediately after verified success.
    /// </summary>
    public async Task<MigrationReport> MigrateAsync(
        IEnumerable<IDatabaseMigration>? migrations = null,
        int maxRetainedSnapshots = MigrationOptions.DefaultMaxRetainedSnapshots,
        bool deleteTemporarySnapshotAfterVerifiedSuccess = true,
        CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            PalmaSqlCipherRuntime.EnsureInitialized();
            var dir = Path.GetDirectoryName(_databasePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            await using var conn = await OpenEncryptedConnectionAsync(ct).ConfigureAwait(false);
            var runner = new MigrationRunner();
            var options = BuildMigrationOptions(maxRetainedSnapshots, deleteTemporarySnapshotAfterVerifiedSuccess);
            var steps = migrations ?? CreateCanonicalMigrations();

            var report = await runner.MigrateAsync(conn, options, steps, ct).ConfigureAwait(false);
            LastMigrationReport = report;
            _schemaReady = report.Outcome is MigrationOutcome.Migrated or MigrationOutcome.UpToDate;
            return report;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Performs a snapshot-protected SQLCipher <c>PRAGMA rekey</c> rotation using Wave 35's shared
    /// re-key coordinator, preserving pre-rekey safety snapshots and automatically restoring on failure.
    /// </summary>
    public Task<MigrationReport> RekeyAsync(string newPassphrase, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newPassphrase);
        var derived = DeriveVaultKeyBytes(newPassphrase);
        try
        {
            return RekeyWithRawKeyAsync(derived, ct);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(derived);
        }
    }

    /// <summary>
    /// Performs a snapshot-protected SQLCipher <c>PRAGMA rekey</c> rotation using a raw 32-byte key.
    /// </summary>
    public Task<MigrationReport> RekeyWithRawKeyAsync(ReadOnlySpan<byte> newRawKey32, CancellationToken ct = default)
    {
        if (newRawKey32.Length != 32)
        {
            throw new ArgumentException("SQLCipher hex key must be exactly 32 bytes (256-bit).", nameof(newRawKey32));
        }

        var newHexKey = Convert.ToHexStringLower(newRawKey32);
        var rekeySql = RekeyCoordinator.FormatSqlCipherHexRekeySql(newRawKey32);
        return RekeyWithPreparedKeyAsync(newHexKey, rekeySql, ct);
    }

    private async Task<MigrationReport> RekeyWithPreparedKeyAsync(
        string newHexKey,
        string rekeySql,
        CancellationToken ct)
    {
        await EnsureReadyAsync(ct).ConfigureAwait(false);
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            PalmaSqlCipherRuntime.EnsureInitialized();
            await using var conn = await OpenEncryptedConnectionAsync(ct).ConfigureAwait(false);
            var options = BuildMigrationOptions(MigrationOptions.DefaultMaxRetainedSnapshots);

            var report = await RekeyCoordinator.RekeyWithSnapshotProtectionAsync(
                conn,
                options,
                async (openConn, innerCt) =>
                {
                    await using var cmd = openConn.CreateCommand();
                    cmd.CommandText = rekeySql;
                    await cmd.ExecuteNonQueryAsync(innerCt).ConfigureAwait(false);
                },
                ct).ConfigureAwait(false);

            LastMigrationReport = report;
            if (report.IntegrityCheckPassed
                && report.Outcome is MigrationOutcome.UpToDate or MigrationOutcome.Migrated)
            {
                _hexKey = newHexKey;
            }

            return report;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task UpsertMemberAsync(FamilyMember member, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(member);
        await EnsureReadyAsync(ct).ConfigureAwait(false);
        var json = JsonSerializer.Serialize(member, JsonOptions);

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await using var conn = await OpenEncryptedConnectionAsync(ct).ConfigureAwait(false);
            await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct).ConfigureAwait(false);

            await using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO family_members (member_id, full_name_latin, ancestral_house, is_living, consent_status, payload_json)
                    VALUES ($id, $name, $house, $living, $consent, $json)
                    ON CONFLICT(member_id) DO UPDATE SET
                        full_name_latin = excluded.full_name_latin,
                        ancestral_house = excluded.ancestral_house,
                        is_living = excluded.is_living,
                        consent_status = excluded.consent_status,
                        payload_json = excluded.payload_json;
                    """;
                cmd.Parameters.AddWithValue("$id", member.MemberId);
                cmd.Parameters.AddWithValue("$name", member.FullNameLatin);
                cmd.Parameters.AddWithValue("$house", member.AncestralHouse);
                cmd.Parameters.AddWithValue("$living", member.IsLiving ? 1 : 0);
                cmd.Parameters.AddWithValue("$consent", (int)member.ConsentStatus);
                cmd.Parameters.AddWithValue("$json", json);
                await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }

            var trustBadge = member.VitalTrustRing == FamilyTrustRing.VerifiedVitalRecord ? "[T] VERIFIED VITAL" : "[U] PRIVACY LOCK";
            var sub = $"{member.FullNameNative} · {member.AncestralHouse} · {member.BirthPlace} · {member.ConsentStatus}";
            await UpsertMemoryIndexCoreAsync(
                conn, tx, member.MemberId, "FAMILY MEMBER", trustBadge, member.AncestralHouse,
                member.FullNameLatin, sub, member.VitalTrustRing, DateTimeOffset.UtcNow,
                $"{member.FullNameLatin} {member.FullNameNative} {member.AncestralHouse} {member.BirthPlace}", ct).ConfigureAwait(false);

            await tx.CommitAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task UpsertEdgeAsync(KinshipEdge edge, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(edge);
        await EnsureReadyAsync(ct).ConfigureAwait(false);
        var json = JsonSerializer.Serialize(edge, JsonOptions);

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await using var conn = await OpenEncryptedConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO kinship_edges (edge_id, from_member_id, to_member_id, edge_kind, payload_json)
                VALUES ($id, $from, $to, $kind, $json)
                ON CONFLICT(edge_id) DO UPDATE SET
                    from_member_id = excluded.from_member_id,
                    to_member_id = excluded.to_member_id,
                    edge_kind = excluded.edge_kind,
                    payload_json = excluded.payload_json;
                """;
            cmd.Parameters.AddWithValue("$id", edge.EdgeId);
            cmd.Parameters.AddWithValue("$from", edge.FromMemberId);
            cmd.Parameters.AddWithValue("$to", edge.ToMemberId);
            cmd.Parameters.AddWithValue("$kind", (int)edge.Kind);
            cmd.Parameters.AddWithValue("$json", json);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task UpsertVitalRecordAsync(VitalRecord record, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        await EnsureReadyAsync(ct).ConfigureAwait(false);
        var json = JsonSerializer.Serialize(record, JsonOptions);

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await using var conn = await OpenEncryptedConnectionAsync(ct).ConfigureAwait(false);
            await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct).ConfigureAwait(false);

            await using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO vital_records (record_id, member_id, trust_ring, payload_json)
                    VALUES ($id, $mid, $ring, $json)
                    ON CONFLICT(record_id) DO UPDATE SET
                        member_id = excluded.member_id,
                        trust_ring = excluded.trust_ring,
                        payload_json = excluded.payload_json;
                    """;
                cmd.Parameters.AddWithValue("$id", record.RecordId);
                cmd.Parameters.AddWithValue("$mid", record.MemberId);
                cmd.Parameters.AddWithValue("$ring", (int)record.TrustRing);
                cmd.Parameters.AddWithValue("$json", json);
                await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }

            await UpsertMemoryIndexCoreAsync(
                conn, tx, record.RecordId, "ARCHIVAL RECORD", "[T] VERIFIED VITAL", record.EventDateIso,
                $"{record.RecordKind} · {record.PlaceName}", record.CitationText,
                record.TrustRing, DateTimeOffset.UtcNow,
                $"{record.RecordKind} {record.PlaceName} {record.CitationText} {record.EventDateIso}", ct).ConfigureAwait(false);

            await tx.CommitAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task UpsertOralStoryAsync(OralStory story, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(story);
        await EnsureReadyAsync(ct).ConfigureAwait(false);
        var json = JsonSerializer.Serialize(story, JsonOptions);
        var ftsBody = string.Join(' ', story.Segments.Select(s => $"{s.OriginalText} {s.TranslatedText}")) + " " + string.Join(' ', story.MentionedPlaces);

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await using var conn = await OpenEncryptedConnectionAsync(ct).ConfigureAwait(false);
            await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct).ConfigureAwait(false);

            await using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO oral_stories (story_id, storyteller_member_id, source_lang, recorded_at_utc, payload_json)
                    VALUES ($id, $mid, $lang, $ts, $json)
                    ON CONFLICT(story_id) DO UPDATE SET
                        storyteller_member_id = excluded.storyteller_member_id,
                        source_lang = excluded.source_lang,
                        recorded_at_utc = excluded.recorded_at_utc,
                        payload_json = excluded.payload_json;
                    """;
                cmd.Parameters.AddWithValue("$id", story.StoryId);
                cmd.Parameters.AddWithValue("$mid", story.StorytellerMemberId);
                cmd.Parameters.AddWithValue("$lang", story.SourceLanguageCode);
                cmd.Parameters.AddWithValue("$ts", story.RecordedAtUtc.ToString("O"));
                cmd.Parameters.AddWithValue("$json", json);
                await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }

            await UpsertMemoryIndexCoreAsync(
                conn, tx, story.StoryId, "ORAL HISTORY", "[A] ORAL MEMORY", $"{story.SourceLanguageCode} → {story.TargetLanguageCode} · {story.DurationLabel}",
                story.Title, $"Original audio untouched · {story.LinkedMemberIds.Length} linked relatives · {story.VisibilityCircle}",
                FamilyTrustRing.OralMemoryOrDraft, story.RecordedAtUtc, ftsBody, ct).ConfigureAwait(false);

            await tx.CommitAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task UpsertGatheringAsync(FamilyGathering gathering, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(gathering);
        await EnsureReadyAsync(ct).ConfigureAwait(false);
        var json = JsonSerializer.Serialize(gathering, JsonOptions);

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await using var conn = await OpenEncryptedConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO family_gatherings (gathering_id, title, start_utc, payload_json)
                VALUES ($id, $title, $ts, $json)
                ON CONFLICT(gathering_id) DO UPDATE SET
                    title = excluded.title,
                    start_utc = excluded.start_utc,
                    payload_json = excluded.payload_json;
                """;
            cmd.Parameters.AddWithValue("$id", gathering.GatheringId);
            cmd.Parameters.AddWithValue("$title", gathering.Title);
            cmd.Parameters.AddWithValue("$ts", gathering.StartUtc.ToString("O"));
            cmd.Parameters.AddWithValue("$json", json);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<FamilyTreeGraph> LoadFamilyGraphAsync(
        string familyTitle,
        string primaryPalma,
        CancellationToken ct = default)
    {
        await EnsureReadyAsync(ct).ConfigureAwait(false);
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await using var conn = await OpenEncryptedConnectionAsync(ct).ConfigureAwait(false);

            var members = await ReadJsonRowsAsync<FamilyMember>(conn, "SELECT payload_json FROM family_members ORDER BY member_id;", ct).ConfigureAwait(false);
            var edges = await ReadJsonRowsAsync<KinshipEdge>(conn, "SELECT payload_json FROM kinship_edges ORDER BY edge_id;", ct).ConfigureAwait(false);
            var vitals = await ReadJsonRowsAsync<VitalRecord>(conn, "SELECT payload_json FROM vital_records ORDER BY record_id;", ct).ConfigureAwait(false);
            var stories = await ReadJsonRowsAsync<OralStory>(conn, "SELECT payload_json FROM oral_stories ORDER BY recorded_at_utc DESC;", ct).ConfigureAwait(false);
            var gatherings = await ReadJsonRowsAsync<FamilyGathering>(conn, "SELECT payload_json FROM family_gatherings ORDER BY start_utc ASC;", ct).ConfigureAwait(false);

            return new FamilyTreeGraph(
                FamilyTitle: familyTitle,
                PrimaryAncestralHouse: primaryPalma,
                Members: members,
                Edges: edges,
                VitalRecords: vitals,
                OralStories: stories,
                Photos: ImmutableArray<HeirloomPhoto>.Empty,
                MigrationWaypoints: ImmutableArray<AncestralWaypoint>.Empty,
                Gatherings: gatherings);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<ImmutableArray<CourtyardFeedItem>> SearchMemoriesAsync(string query, int limit = 25, CancellationToken ct = default)
    {
        await EnsureReadyAsync(ct).ConfigureAwait(false);
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await using var conn = await OpenEncryptedConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();

            if (string.IsNullOrWhiteSpace(query))
            {
                cmd.CommandText = """
                    SELECT item_id, primary_badge, trust_badge, meta_right, title, subtitle, trust_ring
                    FROM family_memory_index
                    ORDER BY updated_at_utc DESC
                    LIMIT $limit;
                    """;
                cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 100));
            }
            else
            {
                var terms = query
                    .Split([' ', '\t', '\r', '\n', '"', '\''], StringSplitOptions.RemoveEmptyEntries)
                    .Select(t => $"\"{t.Replace("\"", string.Empty, StringComparison.Ordinal)}\"*");
                var matchExpr = string.Join(" OR ", terms);
                cmd.CommandText = """
                    SELECT i.item_id, i.primary_badge, i.trust_badge, i.meta_right, i.title, i.subtitle, i.trust_ring
                    FROM family_memories_fts f
                    JOIN family_memory_index i ON i.item_id = f.item_id
                    WHERE family_memories_fts MATCH $q
                    ORDER BY bm25(family_memories_fts)
                    LIMIT $limit;
                    """;
                cmd.Parameters.AddWithValue("$q", matchExpr);
                cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 100));
            }

            var results = ImmutableArray.CreateBuilder<CourtyardFeedItem>();
            await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                results.Add(new CourtyardFeedItem(
                    Id: reader.GetString(0),
                    PrimaryBadge: reader.GetString(1),
                    TrustBadge: reader.GetString(2),
                    MetaRight: reader.GetString(3),
                    Title: reader.GetString(4),
                    Subtitle: reader.GetString(5),
                    TrustRing: (FamilyTrustRing)reader.GetInt32(6)));
            }
            return results.ToImmutable();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAccessibilityProfileAsync(PalmaAccessibilityProfile profile, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        await EnsureReadyAsync(ct).ConfigureAwait(false);
        var json = JsonSerializer.Serialize(profile, JsonOptions);

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await using var conn = await OpenEncryptedConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO family_settings (setting_key, payload_json)
                VALUES ('accessibility_profile', $json)
                ON CONFLICT(setting_key) DO UPDATE SET payload_json = excluded.payload_json;
                """;
            cmd.Parameters.AddWithValue("$json", json);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<PalmaAccessibilityProfile?> LoadAccessibilityProfileAsync(CancellationToken ct = default)
    {
        await EnsureReadyAsync(ct).ConfigureAwait(false);
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await using var conn = await OpenEncryptedConnectionAsync(ct).ConfigureAwait(false);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT payload_json FROM family_settings WHERE setting_key = 'accessibility_profile';";
            var json = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) as string;
            return json is null ? null : JsonSerializer.Deserialize<PalmaAccessibilityProfile>(json, JsonOptions);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task EnsureReadyAsync(CancellationToken ct)
    {
        if (!_schemaReady)
            await InitializeAsync(ct).ConfigureAwait(false);
    }

    private MigrationOptions BuildMigrationOptions(
        int maxRetainedSnapshots,
        bool deleteTemporarySnapshotAfterVerifiedSuccess = true) => new()
    {
        ApplicationId = ApplicationId,
        CurrentAppVersion = _currentAppVersion,
        DatabaseFilePath = _databasePath,
        SnapshotDirectory = _snapshotDirectory,
        MaxRetainedSnapshots = Math.Max(1, maxRetainedSnapshots),
        RequireIntegrityCheckBeforeAndAfter = true,
        DeleteTemporarySnapshotAfterVerifiedSuccess = deleteTemporarySnapshotAfterVerifiedSuccess,
        LegacyBaselineVersionProbeAsync = ProbeLegacySchemaVersionAsync,
        PrepareDatabaseFileReplacementAsync = static _ =>
        {
            SqliteConnection.ClearAllPools();
            return ValueTask.CompletedTask;
        },
    };

    private static async ValueTask<int> ProbeLegacySchemaVersionAsync(DbConnection connection, CancellationToken ct)
    {
        await using (var userVersionCmd = connection.CreateCommand())
        {
            userVersionCmd.CommandText = "PRAGMA user_version;";
            var scalar = await userVersionCmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
            var userVersion = scalar is null or DBNull ? 0 : Convert.ToInt32(scalar, CultureInfo.InvariantCulture);
            if (userVersion > 0)
            {
                return userVersion;
            }
        }

        // Pre-Wave-35 Palma vaults created family_members directly with PRAGMA user_version == 0.
        // Report them as baseline v1 so Wave 35 upgrades them forward seamlessly with zero data loss.
        await using var legacyProbeCmd = connection.CreateCommand();
        legacyProbeCmd.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name = 'family_members';";
        var existingTable = await legacyProbeCmd.ExecuteScalarAsync(ct).ConfigureAwait(false) as string;
        return string.Equals(existingTable, "family_members", StringComparison.Ordinal) ? 1 : 0;
    }

    private SqliteConnection CreateEncryptedConnection()
    {
        var csb = new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        };
        var conn = new SqliteConnection(csb.ToString());
        var activeHexKey = _hexKey;

        // CRITICAL for SQLCipher across Wave 35 snapshot close/reopen cycles:
        // Re-apply PRAGMA key synchronously whenever the connection transitions to Open.
        conn.StateChange += (_, args) =>
        {
            if (args.CurrentState == ConnectionState.Open)
            {
                ApplySqlCipherKeySync(conn, activeHexKey);
            }
        };
        return conn;
    }

    private static void ApplySqlCipherKeySync(SqliteConnection conn, string hexKey)
    {
        using var keyCmd = conn.CreateCommand();
        keyCmd.CommandText = $"PRAGMA key = \"x'{hexKey}'\"; PRAGMA cipher_memory_security = ON;";
        keyCmd.ExecuteNonQuery();
    }

    private async Task<SqliteConnection> OpenEncryptedConnectionAsync(CancellationToken ct)
    {
        var conn = CreateEncryptedConnection();
        try
        {
            await conn.OpenAsync(ct).ConfigureAwait(false);
            await using var checkCmd = conn.CreateCommand();
            checkCmd.CommandText = "SELECT count(*) FROM sqlite_master;";
            _ = await checkCmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
            return conn;
        }
        catch
        {
            await conn.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static async Task<ImmutableArray<T>> ReadJsonRowsAsync<T>(SqliteConnection conn, string sql, CancellationToken ct)
    {
        var builder = ImmutableArray.CreateBuilder<T>();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            var item = JsonSerializer.Deserialize<T>(reader.GetString(0), JsonOptions);
            if (item is not null)
                builder.Add(item);
        }
        return builder.ToImmutable();
    }

    private static async Task UpsertMemoryIndexCoreAsync(
        SqliteConnection conn,
        SqliteTransaction tx,
        string id,
        string primaryBadge,
        string trustBadge,
        string metaRight,
        string title,
        string subtitle,
        FamilyTrustRing trustRing,
        DateTimeOffset updatedAtUtc,
        string ftsBody,
        CancellationToken ct)
    {
        await using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO family_memory_index (item_id, primary_badge, trust_badge, meta_right, title, subtitle, trust_ring, updated_at_utc)
                VALUES ($id, $pb, $tb, $mr, $title, $sub, $ring, $ts)
                ON CONFLICT(item_id) DO UPDATE SET
                    primary_badge = excluded.primary_badge,
                    trust_badge = excluded.trust_badge,
                    meta_right = excluded.meta_right,
                    title = excluded.title,
                    subtitle = excluded.subtitle,
                    trust_ring = excluded.trust_ring,
                    updated_at_utc = excluded.updated_at_utc;
                """;
            cmd.Parameters.AddWithValue("$id", id);
            cmd.Parameters.AddWithValue("$pb", primaryBadge);
            cmd.Parameters.AddWithValue("$tb", trustBadge);
            cmd.Parameters.AddWithValue("$mr", metaRight);
            cmd.Parameters.AddWithValue("$title", title);
            cmd.Parameters.AddWithValue("$sub", subtitle);
            cmd.Parameters.AddWithValue("$ring", (int)trustRing);
            cmd.Parameters.AddWithValue("$ts", updatedAtUtc.ToString("O"));
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await using (var delCmd = conn.CreateCommand())
        {
            delCmd.Transaction = tx;
            delCmd.CommandText = "DELETE FROM family_memories_fts WHERE item_id = $id;";
            delCmd.Parameters.AddWithValue("$id", id);
            await delCmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await using (var insCmd = conn.CreateCommand())
        {
            insCmd.Transaction = tx;
            insCmd.CommandText = "INSERT INTO family_memories_fts (item_id, title, primary_badge, body_text) VALUES ($id, $title, $pb, $body);";
            insCmd.Parameters.AddWithValue("$id", id);
            insCmd.Parameters.AddWithValue("$title", title);
            insCmd.Parameters.AddWithValue("$pb", primaryBadge);
            insCmd.Parameters.AddWithValue("$body", ftsBody);
            await insCmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
    }
}
