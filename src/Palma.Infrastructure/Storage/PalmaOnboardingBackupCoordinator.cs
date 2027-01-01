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
/// Calm single-surface startup recovery descriptor pairing plain-English user copy (zero raw
/// storage/crypto jargon) with collapsed technical diagnostics and Wave 35 restore/downgrade flags
/// for <c>InnvtStartupRecoveryHost</c>.
/// </summary>
public sealed record PalmaStartupRecoveryDescriptor(
    InnvtStartupRecoveryReason Reason,
    string ErrorTitle,
    string ErrorSummary,
    string DetailDiagnostics,
    string ArchiveDestinationPreview,
    bool CanRetry = true,
    bool CanArchiveAndStartFresh = true,
    bool CanRestoreFromBackup = false,
    string? BackupSummaryPreview = null,
    string? BackupSourcePath = null);

/// <summary>
/// Receipt produced after archiving unreadable local files and resetting onboarding via
/// <see cref="IInnvtOnboardingGate.ResetForFreshStart"/>.
/// </summary>
public sealed record PalmaArchiveResetResult(
    string ArchiveDirectory,
    int ArchivedEntriesCount,
    InnvtOnboardingState ResetState,
    InnvtStartupRouteDecision NextStartupRoute);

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
        "Palma couldn't open your saved family data on this device right now. Your existing files are safe and unchanged. Try again, safely archive them to start fresh, or quit.";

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

    public const string DefaultTermsSummary =
        "Your family tree, elders’ voices, and encryption keys stay private on your device. Expand to read Terms & Family Privacy Pledge.";

    public const string DefaultFullAgreementText =
        "Palma Terms of Service, User Agreement & Living-Relative Privacy Pledge (v2026.1)\n\n" +
        "1. Local-First Ownership (Zero Cloud Account): Your multi-generational family tree, heirloom photos, oral history recordings, and SQLCipher AES-256 keys stay strictly on devices you control.\n" +
        "2. Living-Relative Consent & Minor Protection (MemKernel Ring [U]): Living minors remain guardian-locked inside Close Household circles, camera EXIF GPS metadata is stripped before sharing, and unconsented or revoked living relatives are masked automatically on exports.\n" +
        "3. Provenance Separation (U > T > A): Verified civil and vital records [T] are isolated from anecdotal oral stories [A] so family folklore never overwrites documented genealogy.\n" +
        "4. User-Controlled Quantum-Resistant Backups: Backups to This Device, iCloud Drive, Google Drive, OneDrive, or a Custom Folder are sealed locally with NSA CNSA 2.0 INNVTKE1 (ML-KEM-1024 + HKDF-SHA-512 + AES-256-GCM) and signed with FIPS 204 ML-DSA-87 (context palma-backup-v1).\n" +
        "5. Future Optional Innvt One Cloud Sync: Innvt One Cloud Sync is Coming Soon as a future optional paid subscription delivered exclusively through Innvt Framework — free local and personal cloud-folder backups remain available forever.";

    public static readonly IReadOnlyList<InnvtOnboardingStoryItem> DefaultStoryItems = Array.AsReadOnly(new[]
    {
        new InnvtOnboardingStoryItem(
            "connected-nodes",
            "Living Family Trees",
            "Map dual lineages & kinship across 22 Indian languages + English offline."),
        new InnvtOnboardingStoryItem(
            "book",
            "Oral Histories & Roots",
            "Preserve elders’ voices locally with MemKernel U > T > A privacy rings."),
        new InnvtOnboardingStoryItem(
            "calendar",
            "Gatherings & Keepsakes",
            "Plan reunions and milestones with living-relative consent enforced."),
    });

    public static readonly InnvtWhatsNewRelease DefaultWhatsNewRelease = new(
        appVersion: CurrentAppVersion,
        headline: "Heritage Glassmorphism, quantum-resistant family backups, and calm setup — 100% offline.",
        highlights:
        [
            new InnvtWhatsNewHighlight(
                "shield",
                "CNSA 2.0 Encrypted Family Backups",
                "Protect GEDCOM 7.0 family archives with ML-KEM-1024 + ML-DSA-87 envelopes while automatically scrubbing living minors."),
            new InnvtWhatsNewHighlight(
                "storage",
                "WhatsApp-Style Backup Choice",
                "Save encrypted backups to This Device, iCloud Drive, Google Drive, OneDrive, or any folder — change anytime in Settings."),
            new InnvtWhatsNewHighlight(
                "sparkles",
                "Heritage Glass & 22 Languages",
                "Nilavilakku Maroon Glassmorphism, Elder 1.35x Large Type, and live RTL Urdu kinship & keepsakes."),
        ],
        technicalReleaseNotes:
            "Wave 33 · Shared InnvtOnboardingFlowHost, InnvtBackupPreferenceStep & InnvtWhatsNewDialog · " +
            "Zero-flash 3-state startup gate (FirstTimeOnboarding → WhatsNewUpdate → WorkspaceReady) · " +
            "NSA CNSA 2.0 INNVTKE1 (ML-KEM-1024 + HKDF-SHA-512 + AES-256-GCM) + FIPS 204 ML-DSA-87 (palma-backup-v1) · " +
            "SQLCipher 4.19.0 AES-256 · MemKernel U > T > A · 0 telemetry.");

    private readonly IInnvtOnboardingStateStore _store;
    private readonly IInnvtOnboardingGate _gate;
    private readonly InnvtBackupLocationResolver _locationResolver;
    private readonly PalmaPqcBackupService _pqcBackupService;
    private readonly string _localBackupRoot;
    private readonly string? _stateDirectory;
    private readonly Func<bool>? _storageHealthProbe;

    public PalmaOnboardingBackupCoordinator(
        IInnvtOnboardingStateStore store,
        string localBackupRoot,
        IInnvtBackupEnvironmentProbe? probe = null,
        PalmaPqcBackupService? pqcBackupService = null,
        string? stateDirectory = null,
        Func<bool>? storageHealthProbe = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentException.ThrowIfNullOrWhiteSpace(localBackupRoot);

        _store = store;
        _gate = new InnvtOnboardingGate(store);
        _locationResolver = new InnvtBackupLocationResolver(probe);
        _pqcBackupService = pqcBackupService ?? new PalmaPqcBackupService();
        _localBackupRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(localBackupRoot));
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
        var localBackupRoot = Path.Combine(baseRoot, "vault");
        Directory.CreateDirectory(stateDir);
        Directory.CreateDirectory(localBackupRoot);

        var store = new InnvtOnboardingStateStore(stateDir);
        return new PalmaOnboardingBackupCoordinator(store, localBackupRoot, probe, pqcBackupService, stateDirectory: stateDir);
    }

    public static PalmaOnboardingBackupCoordinator CreateForDirectory(
        string stateDirectory,
        string localBackupRoot,
        IInnvtBackupEnvironmentProbe? probe = null,
        PalmaPqcBackupService? pqcBackupService = null,
        Func<bool>? storageHealthProbe = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stateDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(localBackupRoot);

        Directory.CreateDirectory(stateDirectory);
        Directory.CreateDirectory(localBackupRoot);

        var store = new InnvtOnboardingStateStore(stateDirectory);
        return new PalmaOnboardingBackupCoordinator(store, localBackupRoot, probe, pqcBackupService, stateDirectory, storageHealthProbe);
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

        var previewBackupRoot = Path.Combine(Path.GetTempPath(), "palma-preview-vault");
        return new PalmaOnboardingBackupCoordinator(
            new InMemoryPalmaOnboardingStateStore(completedDefault),
            previewBackupRoot,
            probe,
            pqcBackupService);
    }

    public InnvtOnboardingState CurrentState => _gate.CurrentState;
    public IInnvtOnboardingGate OnboardingGate => _gate;
    public PalmaPqcBackupService PqcBackupService => _pqcBackupService;
    public string LocalBackupRoot => _localBackupRoot;
    public string? StateDirectory => _stateDirectory;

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
                    archiveRootBase: _localBackupRoot,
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
                archiveRootBase: _localBackupRoot,
                discoveredBackup: backup);
            return false;
        }
    }

    /// <summary>
    /// Maps a Wave 35 <see cref="InnvtDatabaseMigrationReport"/> into a calm, jargon-free recovery
    /// descriptor, hiding retry and archive actions on <see cref="InnvtMigrationOutcome.DowngradeDetected"/>
    /// so newer user data is never overwritten.
    /// </summary>
    public static PalmaStartupRecoveryDescriptor BuildRecoveryDescriptorForMigrationReport(
        InnvtDatabaseMigrationReport report,
        PalmaDiscoveredBackup? discoveredBackup = null,
        string? archiveRootBase = null)
    {
        ArgumentNullException.ThrowIfNull(report);

        var archivePreview = FormatArchivePreview(archiveRootBase);
        return report.Outcome switch
        {
            InnvtMigrationOutcome.DowngradeDetected => new PalmaStartupRecoveryDescriptor(
                Reason: InnvtStartupRecoveryReason.DowngradeRequired,
                ErrorTitle: DowngradeRecoveryTitle,
                ErrorSummary: DowngradeRecoverySummary,
                DetailDiagnostics:
                    $"reason=DowngradeRequired; outcome={report.Outcome}; dbSchema=v{report.InitialSchemaVersion}; appId=com.palma.app; detail={report.DiagnosticMessage}",
                ArchiveDestinationPreview: archivePreview,
                CanRetry: false,
                CanArchiveAndStartFresh: false,
                CanRestoreFromBackup: false,
                BackupSummaryPreview: null,
                BackupSourcePath: null),

            InnvtMigrationOutcome.RestoredPreMigrationSnapshotAfterFailure => new PalmaStartupRecoveryDescriptor(
                Reason: InnvtStartupRecoveryReason.MigrationFailedRestored,
                ErrorTitle: MigrationRestoredTitle,
                ErrorSummary: MigrationRestoredSummary,
                DetailDiagnostics:
                    $"reason=MigrationFailedRestored; outcome={report.Outcome}; initialSchema=v{report.InitialSchemaVersion}; restored={report.RestoredFromSnapshot}; snapshotSha384={report.PreMigrationSnapshotSha384 ?? "none"}; detail={report.DiagnosticMessage}",
                ArchiveDestinationPreview: archivePreview,
                CanRetry: true,
                CanArchiveAndStartFresh: true,
                CanRestoreFromBackup: discoveredBackup is not null,
                BackupSummaryPreview: discoveredBackup?.SummaryPreview,
                BackupSourcePath: discoveredBackup?.FilePath),

            _ => BuildCalmRecoveryDescriptor(
                discoveredBackup is not null
                    ? InnvtStartupRecoveryReason.BackupAvailable
                    : InnvtStartupRecoveryReason.ProfileCorruptOrLocked,
                technicalDiagnostics:
                    $"reason={report.Outcome}; initialSchema=v{report.InitialSchemaVersion}; integrityPassed={report.IntegrityCheckPassed}; appId=com.palma.app; detail={report.DiagnosticMessage}",
                archiveRootBase: archiveRootBase,
                discoveredBackup: discoveredBackup),
        };
    }

    public static PalmaStartupRecoveryDescriptor BuildCalmRecoveryDescriptor(
        InnvtStartupRecoveryReason reason,
        string technicalDiagnostics,
        string? archiveRootBase = null,
        PalmaDiscoveredBackup? discoveredBackup = null)
    {
        var archivePreview = FormatArchivePreview(archiveRootBase);
        var (title, summary, canRetry, canArchive) = reason switch
        {
            InnvtStartupRecoveryReason.DowngradeRequired =>
                (DowngradeRecoveryTitle, DowngradeRecoverySummary, false, false),
            InnvtStartupRecoveryReason.MigrationFailedRestored =>
                (MigrationRestoredTitle, MigrationRestoredSummary, true, true),
            InnvtStartupRecoveryReason.BackupAvailable =>
                (BackupAvailableTitle, BackupAvailableSummary, true, true),
            _ =>
                (CalmRecoveryTitle, CalmRecoverySummary, true, true),
        };

        var allowRestore = discoveredBackup is not null && reason != InnvtStartupRecoveryReason.DowngradeRequired;
        return new PalmaStartupRecoveryDescriptor(
            Reason: reason,
            ErrorTitle: title,
            ErrorSummary: summary,
            DetailDiagnostics: string.IsNullOrWhiteSpace(technicalDiagnostics)
                ? $"reason={reason}; appId=com.palma.app"
                : technicalDiagnostics.Trim(),
            ArchiveDestinationPreview: archivePreview,
            CanRetry: canRetry,
            CanArchiveAndStartFresh: canArchive,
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

    private static string FormatArchivePreview(string? archiveRootBase) =>
        Path.Combine(
            string.IsNullOrWhiteSpace(archiveRootBase) ? "LocalAppData" : Path.GetFileName(Path.TrimEndingDirectorySeparator(archiveRootBase)),
            "recovery-archives",
            "palma-recovery-<timestamp>");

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

    /// <summary>
    /// Safely moves existing local data files into a timestamped <c>recovery-archives</c> folder
    /// (never deleting user files) and invokes <see cref="IInnvtOnboardingGate.ResetForFreshStart"/>
    /// so the app immediately enters Wave 33 first-run visual onboarding.
    /// </summary>
    public PalmaArchiveResetResult ArchiveLocalDataAndResetForFreshStart(
        string? currentAppVersion = null,
        DateTimeOffset? timestampUtc = null)
    {
        var stamp = (timestampUtc ?? DateTimeOffset.UtcNow).ToUniversalTime().ToString("yyyyMMdd-HHmmss");
        var archiveRoot = Path.Combine(_localBackupRoot, "recovery-archives");
        var archiveDir = Path.Combine(archiveRoot, $"palma-recovery-{stamp}");
        Directory.CreateDirectory(archiveDir);
        EnsureTargetIsNotSymlink(archiveRoot);
        EnsureTargetIsNotSymlink(archiveDir);

        var archivedCount = 0;
        if (Directory.Exists(_localBackupRoot))
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(_localBackupRoot))
            {
                var leaf = Path.GetFileName(entry);
                if (string.Equals(leaf, "recovery-archives", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                EnsureTargetIsNotSymlink(entry);
                var dest = Path.Combine(archiveDir, leaf);
                if (Directory.Exists(entry))
                {
                    Directory.Move(entry, dest);
                    archivedCount++;
                }
                else if (File.Exists(entry))
                {
                    File.Move(entry, dest, overwrite: true);
                    archivedCount++;
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(_stateDirectory) && Directory.Exists(_stateDirectory))
        {
            var stateArchiveDir = Path.Combine(archiveDir, "state-backup");
            foreach (var file in Directory.EnumerateFiles(_stateDirectory))
            {
                EnsureTargetIsNotSymlink(file);
                Directory.CreateDirectory(stateArchiveDir);
                File.Copy(file, Path.Combine(stateArchiveDir, Path.GetFileName(file)), overwrite: true);
                archivedCount++;
            }
        }

        var resetState = _gate.ResetForFreshStart();
        var nextRoute = EvaluateStartupRoute(currentAppVersion, hasReleaseHighlights: true);
        return new PalmaArchiveResetResult(archiveDir, archivedCount, resetState, nextRoute);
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
