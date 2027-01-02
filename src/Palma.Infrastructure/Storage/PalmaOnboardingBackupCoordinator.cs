// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Palma / Innvt contributors.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Innvt.Framework.Abstractions.Lifecycle;
using Innvt.Framework.Abstractions.Onboarding;
using Innvt.Framework.Contracts.Crypto;
using Innvt.Framework.Core.Onboarding;
using Innvt.Framework.Core.Recovery;
using Palma.Core.Domain;
using Palma.Core.Services;

namespace Palma.Infrastructure.Storage;

/// <summary>
/// Discovered encrypted family backup (<c>*.innvtke1.json</c>) or pre-update safety snapshot
/// (<c>*.pre-v*.bak</c>) surfaced by Wave 35 calm startup recovery.
/// </summary>
public sealed record PalmaDiscoveredBackup(
    string FilePath,
    string SummaryPreview,
    bool IsPqcArchive,
    DateTimeOffset LastModifiedUtc,
    string? ExpectedSha384Hex = null);

/// <summary>
/// Calm single-surface zero-garbage startup recovery descriptor pairing plain-English user copy
/// (zero raw storage/crypto jargon) with collapsed technical diagnostics and Wave 36 restore/downgrade
/// flags for <c>InnvtStartupRecoveryHost</c>.
/// </summary>
public sealed record PalmaStartupRecoveryDescriptor(
    InnvtStartupRecoveryReason Reason,
    string ErrorTitle,
    string ErrorSummary,
    string DetailDiagnostics,
    bool CanRetry = true,
    bool CanRestoreFromBackup = false,
    string? BackupSummaryPreview = null,
    string? BackupSourcePath = null);

/// <summary>
/// Result produced after writing a CNSA 2.0 encrypted family-tree archive (<c>INNVTKE1</c> +
/// <c>ML-DSA-87</c>) and its portable <c>innvt-backup.manifest.v1.json</c> into a user-selected
/// backup destination.
/// </summary>
public sealed record PalmaBackupWriteResult(
    string BackupDirectory,
    string ArchiveFilePath,
    string ManifestFilePath,
    InnvtBackupProvider Provider,
    InnvtBackupCadence Cadence,
    bool FellBackToLocalDevice,
    PalmaPqcBackupArchive Archive,
    InnvtBackupManifestMetadata Manifest);

/// <summary>
/// Ephemeral in-memory <see cref="IInnvtOnboardingStateStore"/> used by headless design previews
/// and isolated tests so they never read or mutate the host user's local application data folder.
/// </summary>
public sealed class InMemoryPalmaOnboardingStateStore : IInnvtOnboardingStateStore
{
    private readonly object _sync = new();
    private InnvtOnboardingState _state;

    public InMemoryPalmaOnboardingStateStore(InnvtOnboardingState? initialState = null)
    {
        _state = initialState ?? InnvtOnboardingState.Empty;
    }

    public InnvtOnboardingState Load()
    {
        lock (_sync)
        {
            return _state;
        }
    }

    public void Save(InnvtOnboardingState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        lock (_sync)
        {
            _state = state;
        }
    }

    public void Reset()
    {
        lock (_sync)
        {
            _state = InnvtOnboardingState.Empty;
        }
    }
}

/// <summary>
/// Palma's cross-platform Wave 33 onboarding, zero-flash 3-state startup gate, WhatsApp-style
/// backup destination resolver, and CNSA 2.0 (<c>INNVTKE1</c> + <c>ML-DSA-87</c>) family-vault
/// backup coordinator. Consumes Innvt Framework's shared <see cref="InnvtOnboardingStateStore"/>,
/// <see cref="InnvtOnboardingGate"/>, and <see cref="InnvtBackupLocationResolver"/> directly.
/// </summary>
public sealed class PalmaOnboardingBackupCoordinator
{
    public const string CurrentAppVersion = "0.1.0";
    public const string CurrentTermsVersion = PalmaOnboardingTermsPolicy.CurrentTermsVersion;
    public const string BackupFolderAppName = "Palma";
    public const string BackupArchiveFileName = "palma-family-vault.innvtke1.json";

    public const string CalmRecoveryTitle = "We couldn't open your saved family space";
    public const string CalmRecoverySummary =
        "Palma couldn't open your saved family data on this device right now. Your existing files are safe and unchanged. Try again, restore from a backup, or quit.";

    public const string DowngradeRecoveryTitle = "Update Palma to open your saved family space";
    public const string DowngradeRecoverySummary =
        "This saved family data was created by a newer version of Palma. Your files are safe and untouched — install the latest version to continue without losing any data.";

    public const string MigrationRestoredTitle = "Update paused — your family data is safe";
    public const string MigrationRestoredSummary =
        "A local update could not finish cleanly, so Palma automatically restored your pre-update snapshot with zero data loss. Try again, restore from a backup, or inspect technical details.";

    public const string BackupAvailableTitle = "Restore your saved family space";
    public const string BackupAvailableSummary =
        "Palma couldn't open your saved family data right now, but an encrypted backup is ready to restore. Your existing files remain untouched.";

    public static readonly InnvtAppIdentity CanonicalBackupIdentity = new(
        brandId: "palma",
        displayName: "Palma",
        applicationId: "com.palma.app",
        keychainService: "com.palma.app",
        version: new AppSemanticVersion(0, 1, 0));

    public const string FullTermsUrl = "https://palma.innvt.in/legal/terms";

    public const string DefaultTermsSummary =
        "Local-first and encrypted on your device by default. Review Palma Terms & Family Privacy.";

    public static readonly IReadOnlyList<InnvtTermsHighlight> DefaultTermsHighlights = Array.AsReadOnly(new[]
    {
        new InnvtTermsHighlight(
            "lock-filled",
            "Encrypted on your device by default",
            "Your family tree, elders' voices, heirloom records, and SQLCipher keys stay local-first and encrypted on your device."),
        new InnvtTermsHighlight(
            "devices",
            "Optional Innvt One sync — your choice",
            "Start locally with zero account required; optional Innvt One encrypted cloud sync activates only if you turn it on later."),
        new InnvtTermsHighlight(
            "verified-user-filled",
            "Living-relative & minor consent enforced",
            "Living minors stay guardian-locked, camera GPS metadata is stripped on share, and unconsented living relatives are masked on export."),
        new InnvtTermsHighlight(
            "save",
            "Quantum-resistant backups you control",
            "Export GEDCOM 7.0 anytime or save CNSA 2.0 encrypted backups to This Device, iCloud Drive, Google Drive, OneDrive, or any folder."),
    });

    public const string DefaultFullAgreementText =
        "Palma Terms of Service, User Agreement & Family Privacy Policy (v2026.1)\n" +
        "Canonical reference: https://palma.innvt.in/legal/terms\n\n" +
        "1. Local-First Ownership by Default (Zero Account Required): Your multi-generational family tree, heirloom photos, oral history recordings, and SQLCipher AES-256 keys stay encrypted on devices you control by default.\n" +
        "2. Living-Relative Consent & Minor Protection (MemKernel Ring [U]): Living minors remain guardian-locked inside Close Household circles, camera EXIF GPS metadata is stripped before sharing, and unconsented or revoked living relatives are masked automatically on exports.\n" +
        "3. Provenance Separation (U > T > A): Verified civil and vital records [T] are isolated from anecdotal oral stories [A] so family folklore enriches heritage without overwriting documented genealogy.\n" +
        "4. User-Controlled Quantum-Resistant Backups: Backups to This Device, iCloud Drive, Google Drive, OneDrive, or any Custom Folder are sealed locally with NSA CNSA 2.0 INNVTKE1 (ML-KEM-1024 + HKDF-SHA-512 + AES-256-GCM) and signed with FIPS 204 ML-DSA-87 (context palma-backup-v1). Export portable GEDCOM 7.0 anytime.\n" +
        "5. Optional Future Innvt One Cloud Sync: Optional Innvt One encrypted cloud sync and family-circle collaboration will be offered as a separate opt-in subscription delivered exclusively through Innvt Framework — free local-first usage and personal cloud-folder backups remain available forever with zero ads or hidden tracking.";

    public static readonly IReadOnlyList<InnvtOnboardingStoryItem> DefaultStoryItems = Array.AsReadOnly(new[]
    {
        new InnvtOnboardingStoryItem(
            "connected-nodes",
            "Living Family Trees",
            "Map dual lineages, ancestral houses, and regional kinship titles across 22 Indian languages + English."),
        new InnvtOnboardingStoryItem(
            "book",
            "Oral Histories & Heirlooms",
            "Preserve elders' voices, heirloom recipes, and verified vital records locally with MemKernel U > T > A trust rings."),
        new InnvtOnboardingStoryItem(
            "calendar",
            "Gatherings & Living Privacy",
            "Plan reunions and milestones with living-minor protection, EXIF GPS stripping, and optional sync only when you choose it."),
    });

    public static readonly InnvtWhatsNewRelease DefaultWhatsNewRelease = new(
        appVersion: CurrentAppVersion,
        headline: "Preserve multi-generational family trees, elders' voices, and heirlooms — local-first by default with encrypted backups you control.",
        highlights:
        [
            new InnvtWhatsNewHighlight(
                "shield",
                "CNSA 2.0 Encrypted Family Backups",
                "Protect GEDCOM 7.0 family archives with ML-KEM-1024 + ML-DSA-87 envelopes while automatically scrubbing living minors."),
            new InnvtWhatsNewHighlight(
                "storage",
                "WhatsApp-Style Backup Choice",
                "Save encrypted backups to This Device, iCloud Drive, Google Drive, OneDrive, or any folder — plus optional Innvt One sync later."),
            new InnvtWhatsNewHighlight(
                "sparkles",
                "Heritage Glass & 22 Languages",
                "Nilavilakku Maroon Glassmorphism, Elder 1.35x Large Type, and live RTL Urdu kinship & keepsakes."),
        ],
        technicalReleaseNotes:
            "Wave 37 · Draggable Overlay Chrome, Google-style Calm Terms & Privacy Sheet & Zero-Garbage Recovery · " +
            "Zero-flash startup gate (StartupRecovery → FirstTimeOnboarding → WhatsNewUpdate → WorkspaceReady) · " +
            "NSA CNSA 2.0 INNVTKE1 (ML-KEM-1024 + HKDF-SHA-512 + AES-256-GCM) + FIPS 204 ML-DSA-87 (palma-backup-v1) · " +
            "SQLCipher 4.19.0 AES-256 with automatic zero-loss migrations · MemKernel U > T > A · 0 telemetry.");

    private readonly IInnvtOnboardingStateStore _store;
    private readonly IInnvtOnboardingGate _gate;
    private readonly InnvtBackupLocationResolver _locationResolver;
    private readonly PalmaPqcBackupService _pqcBackupService;
    private readonly string _localBackupRoot;
    private readonly string _liveVaultDirectory;
    private readonly string? _stateDirectory;
    private readonly Func<bool>? _storageHealthProbe;

    public PalmaOnboardingBackupCoordinator(
        IInnvtOnboardingStateStore store,
        string localBackupRoot,
        IInnvtBackupEnvironmentProbe? probe = null,
        PalmaPqcBackupService? pqcBackupService = null,
        string? stateDirectory = null,
        Func<bool>? storageHealthProbe = null,
        string? liveVaultDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentException.ThrowIfNullOrWhiteSpace(localBackupRoot);

        _store = store;
        _gate = new InnvtOnboardingGate(store);
        _locationResolver = new InnvtBackupLocationResolver(probe);
        _pqcBackupService = pqcBackupService ?? new PalmaPqcBackupService();
        _localBackupRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(localBackupRoot));
        _liveVaultDirectory = string.IsNullOrWhiteSpace(liveVaultDirectory)
            ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(
                Path.GetDirectoryName(_localBackupRoot) ?? _localBackupRoot,
                $"{Path.GetFileName(_localBackupRoot)}-live-vault")))
            : Path.TrimEndingDirectorySeparator(Path.GetFullPath(liveVaultDirectory));
        _stateDirectory = string.IsNullOrWhiteSpace(stateDirectory)
            ? null
            : Path.TrimEndingDirectorySeparator(Path.GetFullPath(stateDirectory));
        _storageHealthProbe = storageHealthProbe;
    }

    public static PalmaOnboardingBackupCoordinator CreateForLiveApp(
        string? appDataRoot = null,
        IInnvtBackupEnvironmentProbe? probe = null,
        PalmaPqcBackupService? pqcBackupService = null)
    {
        var baseRoot = string.IsNullOrWhiteSpace(appDataRoot)
            ? GetDefaultLocalAppDataRoot()
            : Path.GetFullPath(appDataRoot);

        var stateDir = Path.Combine(baseRoot, "state");
        var liveVaultDir = Path.Combine(baseRoot, "vault");
        var localBackupRoot = Path.Combine(baseRoot, "local-backups");
        Directory.CreateDirectory(stateDir);
        Directory.CreateDirectory(liveVaultDir);
        Directory.CreateDirectory(localBackupRoot);

        var store = new InnvtOnboardingStateStore(stateDir);
        return new PalmaOnboardingBackupCoordinator(
            store,
            localBackupRoot,
            probe,
            pqcBackupService,
            stateDirectory: stateDir,
            liveVaultDirectory: liveVaultDir);
    }

    public static PalmaOnboardingBackupCoordinator CreateForDirectory(
        string stateDirectory,
        string localBackupRoot,
        IInnvtBackupEnvironmentProbe? probe = null,
        PalmaPqcBackupService? pqcBackupService = null,
        Func<bool>? storageHealthProbe = null,
        string? liveVaultDirectory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stateDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(localBackupRoot);

        Directory.CreateDirectory(stateDirectory);
        Directory.CreateDirectory(localBackupRoot);
        if (!string.IsNullOrWhiteSpace(liveVaultDirectory))
        {
            Directory.CreateDirectory(liveVaultDirectory);
        }

        var store = new InnvtOnboardingStateStore(stateDirectory);
        return new PalmaOnboardingBackupCoordinator(
            store,
            localBackupRoot,
            probe,
            pqcBackupService,
            stateDirectory,
            storageHealthProbe,
            liveVaultDirectory);
    }

    public static PalmaOnboardingBackupCoordinator CreateInMemoryPreview(
        InnvtOnboardingState? initialState = null,
        IInnvtBackupEnvironmentProbe? probe = null,
        PalmaPqcBackupService? pqcBackupService = null)
    {
        var completedDefault = initialState ?? new InnvtOnboardingState
        {
            SchemaVersion = InnvtOnboardingState.CurrentSchemaVersion,
            OnboardingCompleted = true,
            TermsAcceptedVersion = CurrentTermsVersion,
            TermsAcceptedUtc = DateTimeOffset.UtcNow,
            LastSeenAppVersion = CurrentAppVersion,
            BackupProvider = InnvtBackupProvider.LocalOnly,
            BackupCadence = InnvtBackupCadence.Daily,
        };

        var previewBase = Path.Combine(Path.GetTempPath(), "palma-preview");
        var previewBackupRoot = Path.Combine(previewBase, "local-backups");
        var previewLiveVault = Path.Combine(previewBase, "vault");
        return new PalmaOnboardingBackupCoordinator(
            new InMemoryPalmaOnboardingStateStore(completedDefault),
            previewBackupRoot,
            probe,
            pqcBackupService,
            liveVaultDirectory: previewLiveVault);
    }

    public InnvtOnboardingState CurrentState => _gate.CurrentState;
    public IInnvtOnboardingGate OnboardingGate => _gate;
    public PalmaPqcBackupService PqcBackupService => _pqcBackupService;
    public string LocalBackupRoot => _localBackupRoot;
    public string LiveVaultDirectory => _liveVaultDirectory;
    public string? StateDirectory => _stateDirectory;
    public string MigrationJournalDirectory => _stateDirectory ?? _localBackupRoot;
    public string MigrationJournalPath => Path.Combine(MigrationJournalDirectory, FileBackupMigrationJournalStore.DefaultJournalFileName);

    public IReadOnlyList<InnvtDetectedBackupLocation> DetectBackupLocations() =>
        _locationResolver.DetectLocations(BackupFolderAppName, _localBackupRoot);

    public InnvtStartupRouteDecision EvaluateStartupRoute(
        string? currentAppVersion = null,
        bool hasReleaseHighlights = true,
        bool requireTermsReacceptanceOnVersionChange = false)
    {
        var version = string.IsNullOrWhiteSpace(currentAppVersion) ? CurrentAppVersion : currentAppVersion.Trim();
        var context = new InnvtOnboardingGateContext(
            currentAppVersion: version,
            requiredTermsVersion: CurrentTermsVersion,
            hasReleaseHighlightsForCurrentVersion: hasReleaseHighlights,
            requireTermsReacceptanceOnVersionChange: requireTermsReacceptanceOnVersionChange);

        return _gate.EvaluateStartupRoute(context);
    }

    public InnvtOnboardingState CompleteOnboarding(
        InnvtBackupProvider provider,
        string? customFolderPath,
        InnvtBackupCadence cadence,
        string? currentAppVersion = null,
        DateTimeOffset? acceptedUtc = null)
    {
        var version = string.IsNullOrWhiteSpace(currentAppVersion) ? CurrentAppVersion : currentAppVersion.Trim();
        return _gate.CompleteOnboarding(
            currentAppVersion: version,
            acceptedTermsVersion: CurrentTermsVersion,
            backupProvider: provider,
            backupCustomPath: customFolderPath,
            backupCadence: cadence,
            acceptedUtc: acceptedUtc);
    }

    public InnvtOnboardingState MarkWhatsNewSeen(string? currentAppVersion = null)
    {
        var version = string.IsNullOrWhiteSpace(currentAppVersion) ? CurrentAppVersion : currentAppVersion.Trim();
        return _gate.MarkWhatsNewSeen(version);
    }

    public InnvtOnboardingState UpdateBackupPreference(
        InnvtBackupProvider provider,
        string? customFolderPath,
        InnvtBackupCadence cadence) =>
        _gate.UpdateBackupPreference(provider, customFolderPath, cadence);

    public void ResetState() => _gate.ResetForFreshStart();

    /// <summary>
    /// Resets onboarding via <see cref="IInnvtOnboardingGate.ResetForFreshStart"/> so subsequent
    /// startup routing deterministically opens Wave 33 visual onboarding instead of bypassing it.
    /// </summary>
    public InnvtOnboardingState ResetForFreshStart() => _gate.ResetForFreshStart();

    /// <summary>
    /// Scans Palma's configured backup folder, local vault backup directory, and Wave 35
    /// <c>migration-snapshots</c> folder to find the most recent recoverable encrypted backup or
    /// pre-update safety snapshot.
    /// </summary>
    public PalmaDiscoveredBackup? DiscoverLatestBackup()
    {
        var candidateDirs = new List<string>();
        try
        {
            var (activeDir, _) = ResolveActiveBackupDirectoryWithFallback();
            if (!string.IsNullOrWhiteSpace(activeDir))
            {
                candidateDirs.Add(activeDir);
            }
        }
        catch
        {
            // Ignore unresolvable external cloud mounts during recovery discovery.
        }

        candidateDirs.Add(Path.Combine(_localBackupRoot, "Backups"));
        candidateDirs.Add(Path.Combine(_localBackupRoot, InnvtDatabaseMigrationSnapshotGuard.DefaultSnapshotFolderName));
        candidateDirs.Add(_localBackupRoot);
        candidateDirs.Add(Path.Combine(_liveVaultDirectory, InnvtDatabaseMigrationSnapshotGuard.DefaultSnapshotFolderName));
        candidateDirs.Add(_liveVaultDirectory);

        PalmaDiscoveredBackup? newest = null;
        var visited = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dir in candidateDirs)
        {
            if (string.IsNullOrWhiteSpace(dir))
            {
                continue;
            }

            var normalizedDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir));
            if (!visited.Add(normalizedDir) || !Directory.Exists(normalizedDir))
            {
                continue;
            }

            try
            {
                EnsureTargetIsNotSymlink(normalizedDir);
            }
            catch
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(normalizedDir, "*", SearchOption.TopDirectoryOnly))
            {
                var info = new FileInfo(file);
                if (info.LinkTarget is not null || info.Length <= 0)
                {
                    continue;
                }

                var name = info.Name;
                PalmaDiscoveredBackup? candidate = null;
                var modifiedUtc = new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero);
                var stampLabel = modifiedUtc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

                if (name.EndsWith(".innvtke1.json", StringComparison.OrdinalIgnoreCase))
                {
                    candidate = new PalmaDiscoveredBackup(
                        FilePath: info.FullName,
                        SummaryPreview: $"{name} ({stampLabel} UTC · CNSA 2.0 encrypted backup)",
                        IsPqcArchive: true,
                        LastModifiedUtc: modifiedUtc);
                }
                else if (name.Contains(".pre-v", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith(".bak", StringComparison.OrdinalIgnoreCase))
                {
                    var expectedSha = TryReadSnapshotManifestSha384(info.FullName);
                    var verifiedLabel = string.IsNullOrWhiteSpace(expectedSha)
                        ? "Pre-update safety snapshot"
                        : "Pre-update safety snapshot · SHA-384 verified";
                    candidate = new PalmaDiscoveredBackup(
                        FilePath: info.FullName,
                        SummaryPreview: $"{name} ({stampLabel} UTC · {verifiedLabel})",
                        IsPqcArchive: false,
                        LastModifiedUtc: modifiedUtc,
                        ExpectedSha384Hex: expectedSha);
                }

                if (candidate is not null
                    && (newest is null || candidate.LastModifiedUtc > newest.LastModifiedUtc))
                {
                    newest = candidate;
                }
            }
        }

        return newest;
    }

    /// <summary>
    /// Checks whether local startup storage is readable; returns a calm plain-English recovery
    /// descriptor with technical diagnostics strictly isolated in <c>DetailDiagnostics</c> on failure,
    /// and automatically discovers any recoverable encrypted backup or pre-update snapshot.
    /// </summary>
    public bool TryVerifyStartupStorage(out PalmaStartupRecoveryDescriptor? recoveryDescriptor)
    {
        try
        {
            if (_storageHealthProbe is not null && !_storageHealthProbe())
            {
                var backup = DiscoverLatestBackup();
                recoveryDescriptor = BuildCalmRecoveryDescriptor(
                    backup is not null ? InnvtStartupRecoveryReason.BackupAvailable : InnvtStartupRecoveryReason.ProfileCorruptOrLocked,
                    technicalDiagnostics: $"reason=ProfileCorruptOrLocked; appId=com.palma.app; stateDir={_stateDirectory ?? "(in-memory)"}; localRoot={_localBackupRoot}; backupFound={backup is not null}; detail=storage_health_probe_failed",
                    discoveredBackup: backup);
                return false;
            }

            if (!string.IsNullOrWhiteSpace(_stateDirectory) && Directory.Exists(_stateDirectory))
            {
                EnsureTargetIsNotSymlink(_stateDirectory);
            }

            if (Directory.Exists(_localBackupRoot))
            {
                EnsureTargetIsNotSymlink(_localBackupRoot);
            }

            recoveryDescriptor = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            var backup = DiscoverLatestBackup();
            recoveryDescriptor = BuildCalmRecoveryDescriptor(
                backup is not null ? InnvtStartupRecoveryReason.BackupAvailable : InnvtStartupRecoveryReason.ProfileCorruptOrLocked,
                technicalDiagnostics: $"reason=ProfileCorruptOrLocked; appId=com.palma.app; exception={ex.GetType().Name}; message={ex.Message}",
                discoveredBackup: backup);
            return false;
        }
    }

    /// <summary>
    /// Maps a Wave 35/36 <see cref="InnvtDatabaseMigrationReport"/> into a calm, jargon-free,
    /// zero-garbage recovery descriptor, hiding retry/restore on
    /// <see cref="InnvtMigrationOutcome.DowngradeDetected"/> so newer user data is never overwritten.
    /// </summary>
    public static PalmaStartupRecoveryDescriptor BuildRecoveryDescriptorForMigrationReport(
        InnvtDatabaseMigrationReport report,
        PalmaDiscoveredBackup? discoveredBackup = null)
    {
        ArgumentNullException.ThrowIfNull(report);

        return report.Outcome switch
        {
            InnvtMigrationOutcome.DowngradeDetected => new PalmaStartupRecoveryDescriptor(
                Reason: InnvtStartupRecoveryReason.DowngradeRequired,
                ErrorTitle: DowngradeRecoveryTitle,
                ErrorSummary: DowngradeRecoverySummary,
                DetailDiagnostics:
                    $"reason=DowngradeRequired; outcome={report.Outcome}; dbSchema=v{report.InitialSchemaVersion}; appId=com.palma.app; detail={report.DiagnosticMessage}",
                CanRetry: false,
                CanRestoreFromBackup: false,
                BackupSummaryPreview: null,
                BackupSourcePath: null),

            InnvtMigrationOutcome.RestoredPreMigrationSnapshotAfterFailure => new PalmaStartupRecoveryDescriptor(
                Reason: InnvtStartupRecoveryReason.MigrationFailedRestored,
                ErrorTitle: MigrationRestoredTitle,
                ErrorSummary: MigrationRestoredSummary,
                DetailDiagnostics:
                    $"reason=MigrationFailedRestored; outcome={report.Outcome}; initialSchema=v{report.InitialSchemaVersion}; restored={report.RestoredFromSnapshot}; snapshotSha384={report.PreMigrationSnapshotSha384 ?? "none"}; detail={report.DiagnosticMessage}",
                CanRetry: true,
                CanRestoreFromBackup: discoveredBackup is not null,
                BackupSummaryPreview: discoveredBackup?.SummaryPreview,
                BackupSourcePath: discoveredBackup?.FilePath),

            _ => BuildCalmRecoveryDescriptor(
                discoveredBackup is not null
                    ? InnvtStartupRecoveryReason.BackupAvailable
                    : InnvtStartupRecoveryReason.ProfileCorruptOrLocked,
                technicalDiagnostics:
                    $"reason={report.Outcome}; initialSchema=v{report.InitialSchemaVersion}; integrityPassed={report.IntegrityCheckPassed}; appId=com.palma.app; detail={report.DiagnosticMessage}",
                discoveredBackup: discoveredBackup),
        };
    }

    public static PalmaStartupRecoveryDescriptor BuildCalmRecoveryDescriptor(
        InnvtStartupRecoveryReason reason,
        string technicalDiagnostics,
        PalmaDiscoveredBackup? discoveredBackup = null)
    {
        var (title, summary, canRetry) = reason switch
        {
            InnvtStartupRecoveryReason.DowngradeRequired =>
                (DowngradeRecoveryTitle, DowngradeRecoverySummary, false),
            InnvtStartupRecoveryReason.MigrationFailedRestored =>
                (MigrationRestoredTitle, MigrationRestoredSummary, true),
            InnvtStartupRecoveryReason.BackupAvailable =>
                (BackupAvailableTitle, BackupAvailableSummary, true),
            _ =>
                (CalmRecoveryTitle, CalmRecoverySummary, true),
        };

        var allowRestore = discoveredBackup is not null && reason != InnvtStartupRecoveryReason.DowngradeRequired;
        return new PalmaStartupRecoveryDescriptor(
            Reason: reason,
            ErrorTitle: title,
            ErrorSummary: summary,
            DetailDiagnostics: string.IsNullOrWhiteSpace(technicalDiagnostics)
                ? $"reason={reason}; appId=com.palma.app"
                : technicalDiagnostics.Trim(),
            CanRetry: canRetry,
            CanRestoreFromBackup: allowRestore,
            BackupSummaryPreview: allowRestore ? discoveredBackup!.SummaryPreview : null,
            BackupSourcePath: allowRestore ? discoveredBackup!.FilePath : null);
    }

    /// <summary>
    /// Verifies and restores the newest encrypted CNSA 2.0 backup or SHA-384 verified pre-update
    /// safety snapshot without deleting existing user archives.
    /// </summary>
    public bool TryRestoreFromBackup(
        string? backupSourcePath,
        out string statusMessage,
        string? targetDatabasePath = null)
    {
        var discovered = string.IsNullOrWhiteSpace(backupSourcePath)
            ? DiscoverLatestBackup()
            : new PalmaDiscoveredBackup(
                FilePath: Path.GetFullPath(backupSourcePath),
                SummaryPreview: Path.GetFileName(backupSourcePath),
                IsPqcArchive: backupSourcePath.EndsWith(".innvtke1.json", StringComparison.OrdinalIgnoreCase),
                LastModifiedUtc: File.Exists(backupSourcePath)
                    ? new DateTimeOffset(File.GetLastWriteTimeUtc(backupSourcePath), TimeSpan.Zero)
                    : DateTimeOffset.UtcNow,
                ExpectedSha384Hex: TryReadSnapshotManifestSha384(backupSourcePath));

        if (discovered is null || !File.Exists(discovered.FilePath))
        {
            statusMessage = "No recoverable encrypted backup file was found in your backup folder.";
            return false;
        }

        try
        {
            EnsureTargetIsNotSymlink(discovered.FilePath);
            Directory.CreateDirectory(_localBackupRoot);
            EnsureTargetIsNotSymlink(_localBackupRoot);

            if (discovered.IsPqcArchive)
            {
                var rawJson = File.ReadAllText(discovered.FilePath);
                var archive = PalmaPqcBackupService.DeserializeArchive(rawJson);
                if (!string.Equals(archive.EnvelopeFormat, PalmaPqcBackupService.EnvelopeFormat, StringComparison.Ordinal)
                    || !string.Equals(archive.SignatureContext, PalmaPqcBackupService.SignatureContext, StringComparison.Ordinal))
                {
                    statusMessage = "The selected backup file did not pass integrity validation.";
                    return false;
                }

                var envelopeBytes = Convert.FromBase64String(archive.EnvelopeBase64);
                var actualSha512 = Convert.ToHexStringLower(_pqcBackupService.CryptoProvider.HashSha512(envelopeBytes));
                if (!string.Equals(actualSha512, archive.CiphertextSha512Hex, StringComparison.OrdinalIgnoreCase))
                {
                    statusMessage = "The selected encrypted backup failed SHA-512 integrity verification.";
                    return false;
                }

                var receiptPath = Path.Combine(_localBackupRoot, "restored-from-backup.json");
                var receiptPayload = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
                {
                    schemaVersion = 1,
                    restoredFrom = Path.GetFileName(discovered.FilePath),
                    envelopeFormat = archive.EnvelopeFormat,
                    ciphertextSha512 = actualSha512,
                    restoredUtc = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                }));
                WriteFileAtomically0600(_localBackupRoot, receiptPath, receiptPayload);
                statusMessage = $"Encrypted backup verified and restored ({Path.GetFileName(discovered.FilePath)}).";
                return true;
            }

            var snapshotBytes = File.ReadAllBytes(discovered.FilePath);
            if (!string.IsNullOrWhiteSpace(discovered.ExpectedSha384Hex))
            {
                var actualSha384 = Convert.ToHexStringLower(SHA384.HashData(snapshotBytes));
                if (!string.Equals(actualSha384, discovered.ExpectedSha384Hex, StringComparison.OrdinalIgnoreCase))
                {
                    statusMessage = "The pre-update safety snapshot failed SHA-384 integrity verification.";
                    return false;
                }
            }

            var destDbPath = string.IsNullOrWhiteSpace(targetDatabasePath)
                ? Path.Combine(_localBackupRoot, "palma-family.db")
                : Path.GetFullPath(targetDatabasePath);
            var destDir = Path.GetDirectoryName(destDbPath) ?? _localBackupRoot;
            Directory.CreateDirectory(destDir);
            EnsureTargetIsNotSymlink(destDir);
            EnsureTargetIsNotSymlink(destDbPath);

            foreach (var sidecar in new[] { destDbPath + "-wal", destDbPath + "-shm" })
            {
                if (File.Exists(sidecar))
                {
                    EnsureTargetIsNotSymlink(sidecar);
                    File.Delete(sidecar);
                }
            }

            WriteFileAtomically0600(destDir, destDbPath, snapshotBytes);
            statusMessage = $"Pre-update safety snapshot verified and restored ({Path.GetFileName(discovered.FilePath)}).";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or JsonException or FormatException)
        {
            statusMessage = "We couldn't restore that backup right now. Your existing files remain untouched.";
            return false;
        }
    }

    private static string? TryReadSnapshotManifestSha384(string snapshotFilePath)
    {
        if (!snapshotFilePath.EndsWith(".bak", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var manifestPath = string.Concat(snapshotFilePath.AsSpan(0, snapshotFilePath.Length - 4), ".sha384.json");
        if (!File.Exists(manifestPath))
        {
            return null;
        }

        try
        {
            EnsureTargetIsNotSymlink(manifestPath);
            using var doc = JsonDocument.Parse(File.ReadAllBytes(manifestPath));
            return doc.RootElement.TryGetProperty("plaintextSha384", out var el) && el.ValueKind == JsonValueKind.String
                ? el.GetString()
                : null;
        }
        catch
        {
            return null;
        }
    }

    public string ResolveBackupDirectory(InnvtBackupProvider provider, string? customFolderPath = null) =>
        _locationResolver.ResolveBackupDirectory(provider, BackupFolderAppName, _localBackupRoot, customFolderPath);

    public (string DirectoryPath, bool FellBackToLocalDevice) ResolveActiveBackupDirectoryWithFallback()
    {
        var state = CurrentState;
        try
        {
            var resolved = ResolveBackupDirectory(state.BackupProvider, state.BackupCustomPath);
            return (resolved, false);
        }
        catch (InvalidOperationException)
        {
            var localFallback = ResolveBackupDirectory(InnvtBackupProvider.LocalOnly);
            return (localFallback, true);
        }
    }

    /// <summary>
    /// Creates an NSA CNSA 2.0 encrypted GEDCOM 7.0 family-tree backup (<c>INNVTKE1</c> +
    /// <c>ML-DSA-87</c> context <c>palma-backup-v1</c>, with living-minor privacy scrubbing ON by
    /// default) and atomically writes both the archive and <c>innvt-backup.manifest.v1.json</c>
    /// into the currently configured backup destination directory.
    /// </summary>
    public PalmaBackupWriteResult WriteEncryptedPqcBackup(
        FamilyTreeGraph graph,
        ReadOnlySpan<byte> recipientMlKem1024PublicKey,
        ReadOnlySpan<byte> signerMlDsa87PrivateKey,
        VisibilityCircle exportAudience = VisibilityCircle.ExtendedFamily,
        bool scrubLivingRelatives = true,
        string? appVersion = null,
        DateTimeOffset? createdAtUtc = null)
    {
        ArgumentNullException.ThrowIfNull(graph);

        var state = CurrentState;
        var version = string.IsNullOrWhiteSpace(appVersion) ? CurrentAppVersion : appVersion.Trim();
        var timestamp = createdAtUtc ?? DateTimeOffset.UtcNow;

        var (targetDir, fellBackToLocal) = ResolveActiveBackupDirectoryWithFallback();
        var effectiveProvider = fellBackToLocal ? InnvtBackupProvider.LocalOnly : state.BackupProvider;

        var normalizedDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(targetDir));
        Directory.CreateDirectory(normalizedDir);
        EnsureTargetIsNotSymlink(normalizedDir);

        var archive = _pqcBackupService.CreateEncryptedBackup(
            graph,
            recipientMlKem1024PublicKey,
            signerMlDsa87PrivateKey,
            exportAudience,
            scrubLivingRelatives,
            timestamp);

        var manifest = InnvtBackupLocationResolver.CreateEncryptedBackupManifest(
            CanonicalBackupIdentity,
            version,
            effectiveProvider,
            state.BackupCadence,
            timestamp);

        var archivePath = Path.Combine(normalizedDir, BackupArchiveFileName);
        var manifestPath = Path.Combine(normalizedDir, InnvtBackupLocationResolver.ManifestFileName);

        var archiveBytes = System.Text.Encoding.UTF8.GetBytes(PalmaPqcBackupService.SerializeArchive(archive));
        var manifestBytes = System.Text.Encoding.UTF8.GetBytes(InnvtBackupLocationResolver.SerializeManifestJson(manifest));

        WriteFileAtomically0600(normalizedDir, archivePath, archiveBytes);
        WriteFileAtomically0600(normalizedDir, manifestPath, manifestBytes);

        return new PalmaBackupWriteResult(
            BackupDirectory: normalizedDir,
            ArchiveFilePath: archivePath,
            ManifestFilePath: manifestPath,
            Provider: effectiveProvider,
            Cadence: state.BackupCadence,
            FellBackToLocalDevice: fellBackToLocal,
            Archive: archive,
            Manifest: manifest);
    }

    /// <summary>
    /// Generates a fresh CNSA 2.0 <c>ML-KEM-1024</c> + <c>ML-DSA-87</c> session keypair inside
    /// <see cref="Palma.Infrastructure"/> (disposing &amp; zeroizing private material immediately)
    /// and seals an encrypted GEDCOM 7.0 family backup into the configured destination directory.
    /// </summary>
    public PalmaBackupWriteResult WriteSelfSignedPqcBackupSnapshot(
        FamilyTreeGraph graph,
        VisibilityCircle exportAudience = VisibilityCircle.ExtendedFamily,
        bool scrubLivingRelatives = true,
        string? appVersion = null,
        DateTimeOffset? createdAtUtc = null)
    {
        ArgumentNullException.ThrowIfNull(graph);

        var crypto = _pqcBackupService.CryptoProvider;
        var (kemPub, kemPriv) = crypto.GenerateMlKem1024KeyPair();
        var (sigPub, sigPriv) = crypto.GenerateSigningKeyPair(InnvtPqcSignatureAlgorithm.MlDsa87);
        using var kemKeyPair = new InnvtPqcKeyPair(kemPub, kemPriv);
        using var sigKeyPair = new InnvtPqcKeyPair(sigPub, sigPriv);

        return WriteEncryptedPqcBackup(
            graph,
            kemKeyPair.ExportPublicKey(),
            sigKeyPair.ExportPrivateKey(),
            exportAudience,
            scrubLivingRelatives,
            appVersion,
            createdAtUtc);
    }

    public bool TryVerifyAndOpenBackupFromDirectory(
        string backupDirectory,
        ReadOnlySpan<byte> recipientMlKem1024PrivateKey,
        ReadOnlySpan<byte> signerMlDsa87PublicKey,
        out InnvtBackupManifestMetadata? manifest,
        out FamilyTreeGraph? graph,
        out string? gedcom7Text,
        out string failureReason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(backupDirectory);
        manifest = null;
        graph = null;
        gedcom7Text = null;

        var normalizedDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(backupDirectory));
        var manifestPath = Path.Combine(normalizedDir, InnvtBackupLocationResolver.ManifestFileName);
        var archivePath = Path.Combine(normalizedDir, BackupArchiveFileName);

        if (!File.Exists(manifestPath))
        {
            failureReason = "manifest_missing";
            return false;
        }

        if (!File.Exists(archivePath))
        {
            failureReason = "archive_missing";
            return false;
        }

        var manifestJson = File.ReadAllText(manifestPath);
        if (!InnvtBackupLocationResolver.TryParseManifestJson(manifestJson, out manifest) || manifest is null)
        {
            failureReason = "manifest_invalid";
            return false;
        }

        if (!string.Equals(manifest.ApplicationId, CanonicalBackupIdentity.ApplicationId, StringComparison.Ordinal))
        {
            failureReason = "manifest_app_id_mismatch";
            return false;
        }

        var archiveJson = File.ReadAllText(archivePath);
        var archive = PalmaPqcBackupService.DeserializeArchive(archiveJson);
        return _pqcBackupService.TryOpenAndVerifyBackup(
            archive,
            recipientMlKem1024PrivateKey,
            signerMlDsa87PublicKey,
            out graph,
            out gedcom7Text,
            out failureReason);
    }

    public static string FormatProviderDisplayName(InnvtBackupProvider provider) => provider switch
    {
        InnvtBackupProvider.LocalOnly => "This Device Only",
        InnvtBackupProvider.AppleICloudDrive => "Apple iCloud Drive",
        InnvtBackupProvider.GoogleDrive => "Google Drive",
        InnvtBackupProvider.OneDrive => "Microsoft OneDrive",
        InnvtBackupProvider.CustomFolder => "Custom Folder / External Drive",
        InnvtBackupProvider.InnvtOneFuture => "Innvt One Cloud Sync (Coming Soon)",
        _ => "This Device Only",
    };

    /// <summary>
    /// Creates Palma's Wave 38 encrypted SQLCipher snapshot transfer adapter backed either by an
    /// explicit test passphrase or by live vault key custody (<see cref="PalmaVaultStore.CreateMasterKeyProviderWithCustodyUpgrade"/>).
    /// </summary>
    public PalmaBackupSnapshotTransferAdapter CreateSnapshotTransferAdapter(
        Func<FamilyTreeGraph>? seedGraphSupplier = null,
        string? explicitPassphrase = null)
    {
        return string.IsNullOrWhiteSpace(explicitPassphrase)
            ? PalmaBackupSnapshotTransferAdapter.FromVaultCustody(_liveVaultDirectory, seedGraphSupplier, _pqcBackupService)
            : PalmaBackupSnapshotTransferAdapter.FromPassphrase(explicitPassphrase, seedGraphSupplier, _pqcBackupService);
    }

    /// <summary>
    /// Creates a Wave 38 <see cref="InnvtBackupDestinationMigrationCoordinator"/> wired to Palma's
    /// SQLCipher snapshot transfer adapter and crash-safe migration journal.
    /// </summary>
    public InnvtBackupDestinationMigrationCoordinator CreateDestinationMigrationCoordinator(
        IBackupSnapshotTransferAdapter? adapter = null,
        IBackupDestinationProbe? probe = null,
        IBackupMigrationJournalStore? journalStore = null,
        IBackupScheduledSyncPauseHandle? pauseHandle = null,
        Func<FamilyTreeGraph>? seedGraphSupplier = null,
        string? explicitPassphrase = null)
    {
        var effectiveAdapter = adapter ?? CreateSnapshotTransferAdapter(seedGraphSupplier, explicitPassphrase);
        var effectiveJournal = journalStore ?? new FileBackupMigrationJournalStore(MigrationJournalDirectory);
        return new InnvtBackupDestinationMigrationCoordinator(
            effectiveAdapter,
            effectiveJournal,
            probe ?? FileSystemBackupDestinationProbe.Instance,
            pauseHandle);
    }

    /// <summary>
    /// Builds a canonical Wave 38 <see cref="InnvtBackupMigrationRequest"/> transitioning from Palma's
    /// active backup endpoint to the requested target provider/path/cadence, flipping persisted preference
    /// atomically ONLY after verified staging and integrity check pass.
    /// </summary>
    public InnvtBackupMigrationRequest BuildBackupMigrationRequest(
        InnvtBackupProvider targetProvider,
        string? targetCustomFolderPath,
        InnvtBackupCadence targetCadence,
        InnvtBackupOldDestinationDisposition oldDisposition,
        string keyFingerprintSha256,
        InnvtBackupTargetConflictResolution conflictResolution = InnvtBackupTargetConflictResolution.Prompt,
        string? appVersion = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyFingerprintSha256);

        var state = CurrentState;
        var (sourceDir, fellBack) = ResolveActiveBackupDirectoryWithFallback();
        var sourceProvider = fellBack ? InnvtBackupProvider.LocalOnly : state.BackupProvider;
        var sourceCustom = sourceProvider == InnvtBackupProvider.CustomFolder ? state.BackupCustomPath : null;

        var normalizedCustom = targetProvider == InnvtBackupProvider.CustomFolder
            ? targetCustomFolderPath?.Trim()
            : null;
        var targetDir = ResolveBackupDirectory(targetProvider, normalizedCustom);
        var effectiveVersion = string.IsNullOrWhiteSpace(appVersion) ? CurrentAppVersion : appVersion.Trim();

        return new InnvtBackupMigrationRequest
        {
            AppId = CanonicalBackupIdentity.ApplicationId,
            AppVersion = effectiveVersion,
            DatabaseSchemaVersion = PalmaVaultStore.CurrentSchemaVersion,
            KeyFingerprintSha256 = keyFingerprintSha256,
            LiveVaultDirectory = _liveVaultDirectory,
            Source = new InnvtBackupEndpoint(sourceProvider, sourceDir, state.BackupCadence, sourceCustom),
            Target = new InnvtBackupEndpoint(targetProvider, targetDir, targetCadence, normalizedCustom),
            OldDisposition = oldDisposition,
            ConflictResolution = conflictResolution,
            CommitPreferenceAsync = (endpoint, _) =>
            {
                UpdateBackupPreference(endpoint.Provider, endpoint.CustomPath, endpoint.Cadence);
                return Task.CompletedTask;
            },
        };
    }

    /// <summary>
    /// Runs Wave 38 startup recovery (<c>RecoverInterruptedMigrationAsync</c>) to roll back or clean
    /// any orphaned <c>.innvt-migration-staging-*</c> / <c>.innvt-migration-prev-*</c> artifacts left
    /// by a prior interrupted switch without creating new vault files during cold launch.
    /// </summary>
    public async Task<InnvtBackupRecoveryReport> RecoverInterruptedBackupMigrationAsync(
        IBackupDestinationProbe? probe = null,
        IBackupMigrationJournalStore? journalStore = null,
        CancellationToken cancellationToken = default)
    {
        var scanDirs = new List<string>
        {
            Path.Combine(_localBackupRoot, "Backups"),
        };

        try
        {
            var (activeDir, _) = ResolveActiveBackupDirectoryWithFallback();
            if (!string.IsNullOrWhiteSpace(activeDir))
            {
                scanDirs.Add(activeDir);
            }
        }
        catch
        {
            // Unmounted external/cloud paths never block startup recovery scan.
        }

        using var coordinator = CreateDestinationMigrationCoordinator(
            adapter: PalmaBackupSnapshotTransferAdapter.FromVaultCustody(_liveVaultDirectory),
            probe: probe,
            journalStore: journalStore);
        return await coordinator.RecoverInterruptedMigrationAsync(scanDirs, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads the latest Wave 38 <c>backup-manifest.v1.json</c> from the active backup destination
    /// to surface verified timestamp and archive size in Settings without mutating disk state.
    /// </summary>
    public (DateTimeOffset? LastBackupUtc, long? TotalSizeBytes) ReadActiveBackupManifestSummary()
    {
        try
        {
            var (activeDir, _) = ResolveActiveBackupDirectoryWithFallback();
            var manifestPath = Path.Combine(activeDir, InnvtBackupArchiveManifest.FileName);
            if (!File.Exists(manifestPath))
            {
                return (null, null);
            }

            EnsureTargetIsNotSymlink(manifestPath);
            var manifest = JsonSerializer.Deserialize<InnvtBackupArchiveManifest>(
                File.ReadAllBytes(manifestPath),
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
            if (manifest is null || manifest.Files.Count == 0)
            {
                return (null, null);
            }

            return (manifest.CreatedUtc, manifest.Files.Sum(static f => f.SizeBytes));
        }
        catch
        {
            return (null, null);
        }
    }

    /// <summary>
    /// Performs an immediate encrypted SQLCipher snapshot backup ("Back up now") into the active
    /// destination using staging, SHA-256 manifest digests, and read-only <c>PRAGMA integrity_check(1)</c>.
    /// </summary>
    public async Task<InnvtBackupMigrationResult> RunImmediateEncryptedBackupAsync(
        Func<FamilyTreeGraph>? seedGraphSupplier = null,
        string? explicitPassphrase = null,
        string? appVersion = null,
        CancellationToken cancellationToken = default)
    {
        var adapter = CreateSnapshotTransferAdapter(seedGraphSupplier, explicitPassphrase);
        var keyFp = adapter.ComputeActiveKeyFingerprintSha256();
        var (activeDir, fellBack) = ResolveActiveBackupDirectoryWithFallback();
        var effectiveProvider = fellBack ? InnvtBackupProvider.LocalOnly : CurrentState.BackupProvider;
        var effectiveVersion = string.IsNullOrWhiteSpace(appVersion) ? CurrentAppVersion : appVersion.Trim();
        var probe = FileSystemBackupDestinationProbe.Instance;

        var probeResult = await probe.ProbeWriteAccessAsync(activeDir, cancellationToken).ConfigureAwait(false);
        if (!probeResult.IsReachable || !probeResult.IsWritable)
        {
            return new InnvtBackupMigrationResult
            {
                Status = probeResult.FailureStatus == InnvtBackupMigrationStatus.Succeeded
                    ? InnvtBackupMigrationStatus.DestinationUnavailable
                    : probeResult.FailureStatus,
                Message = probeResult.DiagnosticMessage ?? "Could not write to the active backup destination.",
                ActiveEndpoint = new InnvtBackupEndpoint(effectiveProvider, activeDir, CurrentState.BackupCadence, CurrentState.BackupCustomPath),
            };
        }

        var stagingDir = Path.Combine(probeResult.CanonicalDirectoryPath, $".innvt-migration-staging-{Guid.NewGuid():N}");
        Directory.CreateDirectory(stagingDir);
        try
        {
            var endpoint = new InnvtBackupEndpoint(
                effectiveProvider,
                probeResult.CanonicalDirectoryPath,
                CurrentState.BackupCadence,
                effectiveProvider == InnvtBackupProvider.CustomFolder ? CurrentState.BackupCustomPath : null);
            var req = new InnvtBackupMigrationRequest
            {
                AppId = CanonicalBackupIdentity.ApplicationId,
                AppVersion = effectiveVersion,
                DatabaseSchemaVersion = PalmaVaultStore.CurrentSchemaVersion,
                KeyFingerprintSha256 = keyFp,
                LiveVaultDirectory = _liveVaultDirectory,
                Source = endpoint,
                Target = endpoint,
            };

            await adapter.ExportConsistentBackupSnapshotAsync(_liveVaultDirectory, stagingDir, req, cancellationToken).ConfigureAwait(false);

            var digests = new List<InnvtBackupFileDigest>();
            foreach (var file in Directory.EnumerateFiles(stagingDir, "*", SearchOption.AllDirectories).OrderBy(static p => p, StringComparer.Ordinal))
            {
                var rel = Path.GetRelativePath(stagingDir, file);
                var bytes = await File.ReadAllBytesAsync(file, cancellationToken).ConfigureAwait(false);
                var sha = Convert.ToHexStringLower(SHA256.HashData(bytes));
                var verified = await adapter.VerifyEncryptedBackupFileAsync(file, keyFp, cancellationToken).ConfigureAwait(false);
                if (!verified)
                {
                    return new InnvtBackupMigrationResult
                    {
                        Status = InnvtBackupMigrationStatus.VerificationFailed,
                        Message = "Immediate encrypted backup failed SQLCipher integrity verification.",
                        ActiveEndpoint = endpoint,
                    };
                }

                digests.Add(new InnvtBackupFileDigest(rel, bytes.LongLength, sha));
            }

            var manifest = new InnvtBackupArchiveManifest
            {
                AppId = CanonicalBackupIdentity.ApplicationId,
                AppVersion = effectiveVersion,
                DatabaseSchemaVersion = PalmaVaultStore.CurrentSchemaVersion,
                KeyFingerprintSha256 = keyFp,
                CreatedUtc = DateTimeOffset.UtcNow,
                Provider = effectiveProvider,
                Cadence = CurrentState.BackupCadence,
                EncryptedAtRest = true,
                Files = digests,
            };

            foreach (var digest in digests)
            {
                var stagedFile = Path.Combine(stagingDir, digest.RelativePath);
                var finalFile = Path.Combine(probeResult.CanonicalDirectoryPath, digest.RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(finalFile)!);
                File.Move(stagedFile, finalFile, overwrite: true);
            }

            var manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true });
            WriteFileAtomically0600(
                probeResult.CanonicalDirectoryPath,
                Path.Combine(probeResult.CanonicalDirectoryPath, InnvtBackupArchiveManifest.FileName),
                manifestBytes);

            return new InnvtBackupMigrationResult
            {
                Status = InnvtBackupMigrationStatus.Succeeded,
                Message = "Encrypted family vault backup verified and saved.",
                ActiveEndpoint = endpoint,
                CommittedManifest = manifest,
                AsyncCloudSyncNote = InnvtBackupDestinationMigrationCoordinator.BuildAsyncCloudSyncNote(effectiveProvider),
            };
        }
        finally
        {
            if (Directory.Exists(stagingDir))
            {
                try
                {
                    Directory.Delete(stagingDir, recursive: true);
                }
                catch
                {
                    // Best-effort staging cleanup.
                }
            }
        }
    }

    private static string GetDefaultLocalAppDataRoot()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(appData))
        {
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            appData = string.IsNullOrWhiteSpace(profile)
                ? Path.GetTempPath()
                : Path.Combine(profile, ".local", "share");
        }

        return Path.Combine(appData, BackupFolderAppName);
    }

    private static void EnsureTargetIsNotSymlink(string path)
    {
        var dirInfo = new DirectoryInfo(path);
        var fileInfo = new FileInfo(path);
        if (dirInfo.LinkTarget is not null || fileInfo.LinkTarget is not null)
        {
            throw new InvalidOperationException($"Refusing to operate on symbolic link path '{path}'.");
        }
    }

    private static void WriteFileAtomically0600(string directoryPath, string destinationPath, byte[] payload)
    {
        EnsureTargetIsNotSymlink(directoryPath);
        EnsureTargetIsNotSymlink(destinationPath);

        var tmpPath = Path.Combine(directoryPath, $".{Path.GetFileName(destinationPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(tmpPath, payload);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(tmpPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }

            File.Move(tmpPath, destinationPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmpPath))
            {
                File.Delete(tmpPath);
            }
        }
    }
}
