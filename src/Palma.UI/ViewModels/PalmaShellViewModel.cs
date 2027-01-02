// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using System.Collections.ObjectModel;
using Avalonia.Collections;
using Avalonia.Media;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Innvt.Framework.Abstractions.Lifecycle;
using Innvt.Framework.Abstractions.Onboarding;
using Innvt.Framework.Avalonia.Controls;
using Innvt.Framework.Avalonia.Controls.Onboarding;
using Innvt.Framework.Avalonia.Presentation;
using Innvt.Framework.Core.Onboarding;
using Palma.Core.Domain;
using Palma.Core.Services;
using Palma.Infrastructure.Memory;
using Palma.Infrastructure.Storage;

namespace Palma.UI.ViewModels;

public sealed record PalmaQuickSearchHit(
    string SectionId,
    string Badge,
    string Title,
    string Subtitle);

public partial class PalmaShellViewModel : ObservableObject, IAsyncDisposable
{
    private readonly KinshipPackRegistry _packRegistry = new();
    private readonly KinshipPathResolver _pathResolver;
    private readonly FamilyMemKernelService _memKernel;
    private readonly PalmaOnboardingBackupCoordinator _onboardingCoordinator;
    private readonly string _effectiveAppVersion;

    [ObservableProperty] private string _activeNavId = "courtyard";
    [ObservableProperty] private string _activeSectionTitle = "Family Courtyard";
    [ObservableProperty] private ThemeVariant _activeTheme = ThemeVariant.Dark;
    [ObservableProperty] private bool _isSolidGlass;
    [ObservableProperty] private bool _isDesktopWindowHost;
    [ObservableProperty] private bool _showSimulatedTrafficLights = true;
    [ObservableProperty] private bool _isCompactViewport;
    [ObservableProperty] private bool _isTabletSplitViewport;

    [ObservableProperty] private InnvtStartupStage _activeStartupStage = InnvtStartupStage.Workspace;
    [ObservableProperty] private InnvtStartupRouteDecision _startupRoute = InnvtStartupRouteDecision.WorkspaceReady;
    [ObservableProperty] private bool _isStartupRecoveryVisible;
    [ObservableProperty] private InnvtStartupRecoveryReason _startupRecoveryReason = InnvtStartupRecoveryReason.ProfileCorruptOrLocked;
    [ObservableProperty] private string _startupRecoveryTitle = PalmaOnboardingBackupCoordinator.CalmRecoveryTitle;
    [ObservableProperty] private string _startupRecoverySummary = PalmaOnboardingBackupCoordinator.CalmRecoverySummary;
    [ObservableProperty] private string? _startupRecoveryDiagnostics;
    [ObservableProperty] private bool _canRetryStartupRecovery = true;
    [ObservableProperty] private bool _canRestoreFromBackup;
    [ObservableProperty] private string? _startupRecoveryBackupPreview;
    [ObservableProperty] private string? _startupRecoveryBackupSourcePath;
    [ObservableProperty] private string? _startupRecoveryStatusMessage;
    [ObservableProperty] private bool _isStartupRecoveryBusy;
    [ObservableProperty] private string? _startupRecoveryBusyMessage;

    [ObservableProperty] private bool _isFirstRunOnboardingVisible;
    [ObservableProperty] private bool _isWhatsNewVisible;
    [ObservableProperty] private bool _isBackupSettingsSheetOpen;
    [ObservableProperty] private bool _isTermsDialogOpen;
    [ObservableProperty] private bool _isSettingsFullTermsDocumentVisible;
    [ObservableProperty] private InnvtBackupProvider _selectedBackupProvider = InnvtBackupProvider.LocalOnly;
    [ObservableProperty] private string? _backupCustomPath;
    [ObservableProperty] private InnvtBackupCadence _selectedBackupCadence = InnvtBackupCadence.Daily;
    [ObservableProperty] private InnvtBackupProvider _pendingBackupProvider = InnvtBackupProvider.LocalOnly;
    [ObservableProperty] private InnvtBackupCadence _pendingBackupCadence = InnvtBackupCadence.Daily;
    [ObservableProperty] private InnvtBackupOldDestinationDisposition _backupOldDisposition =
        InnvtBackupOldDestinationDisposition.RemoveAfterVerifiedCommit;
    [ObservableProperty] private bool _isBackupDestinationPickerOpen;
    [ObservableProperty] private DateTimeOffset? _lastBackupUtc;
    [ObservableProperty] private long? _lastBackupSizeBytes;
    [ObservableProperty] private InnvtBackupMigrationResult? _lastBackupMigrationResult;
    [ObservableProperty] private InnvtBackupRecoveryReport? _lastInterruptedBackupRecoveryReport;
    [ObservableProperty] private IReadOnlyList<InnvtDetectedBackupLocation> _detectedBackupLocations = [];
    [ObservableProperty] private string _activeBackupSummary = "This Device Only · Daily";
    [ObservableProperty] private string _activeBackupDirectoryPath = string.Empty;
    [ObservableProperty] private string _activeBackupDirectoryPreview = string.Empty;
    [ObservableProperty] private string _backupOperationStatus =
        "CNSA 2.0 INNVTKE1 (ML-KEM-1024 + AES-256-GCM) + ML-DSA-87 (palma-backup-v1) ready · 0 cloud bytes.";

    [ObservableProperty] private bool _isAskAvaOpen;
    [ObservableProperty] private bool _isQuickSearchOpen;
    [ObservableProperty] private bool _isRedactionSheetOpen;
    [ObservableProperty] private bool _isWelcomeVisible;
    [ObservableProperty] private bool _isSettingsActive;

    [ObservableProperty] private string _quickSearchQuery = string.Empty;
    [ObservableProperty] private bool _isStoryRecording;
    [ObservableProperty] private bool _isMotherTonguePlaying;
    [ObservableProperty] private string _oralStudioStatus =
        "100% offline · Original voice untouched · MemKernel Ring [A]";

    [ObservableProperty] private string _activePackId = KinshipPackRegistry.IndiaPackId;
    [ObservableProperty] private string _activeLanguageCode = "ml-IN";
    [ObservableProperty] private string _activeLanguageDisplay = "മലയാളം · EN (+21)";
    [ObservableProperty] private FlowDirection _activeFlowDirection = FlowDirection.LeftToRight;

    [ObservableProperty] private bool _isElderModeEnabled;
    [ObservableProperty] private double _activeBodyFontSize = 13.5;
    [ObservableProperty] private double _activeHeadingFontSize = 22;
    [ObservableProperty] private bool _isOptionalE2eeSyncEnabled;
    [ObservableProperty] private bool _scrubLivingOnExport = true;

    [ObservableProperty] private FamilyTreeGraph _familyGraph;
    [ObservableProperty] private FamilyMember _selectedMember;
    [ObservableProperty] private KinshipPathResolution _activeKinshipPath;
    [ObservableProperty] private OralStory _activeOralStory;
    [ObservableProperty] private FamilyGathering _activeGathering;
    [ObservableProperty] private PrivacyRedactionPreview _redactionPreview;

    [ObservableProperty] private string _askAvaPrompt = string.Empty;
    [ObservableProperty] private string _askAvaResponse =
        "Ask about family relationships, recorded oral stories, or verified vital records offline. MemKernel U > T > A keeps living-relative privacy locks [U] and verified civil dates [T] isolated from oral memories [A].";

    [ObservableProperty] private string _exportStatusMessage =
        "Ready · Living minors & unconsented/revoked living relatives are scrubbed automatically before export.";

    public AvaloniaList<SpatialNavItem> PrimaryNavItems { get; } = [];
    public AvaloniaList<SpatialCollectionItem> CollectionItems { get; } = [];
    public ObservableCollection<KinshipLanguageDescriptor> AvailableLanguages { get; } = [];
    public ObservableCollection<CourtyardFeedItem> RecentMemories { get; } = [];
    public ObservableCollection<FamilyMilestone> UpcomingMilestones { get; } = [];
    public ObservableCollection<PalmaQuickSearchHit> QuickSearchResults { get; } = [];

    public PalmaShellViewModel()
        : this(PalmaOnboardingBackupCoordinator.CreateInMemoryPreview(), evaluateStartupGate: true)
    {
    }

    public PalmaShellViewModel(
        PalmaOnboardingBackupCoordinator onboardingCoordinator,
        bool evaluateStartupGate = true,
        string? appVersionOverride = null)
    {
        ArgumentNullException.ThrowIfNull(onboardingCoordinator);
        _onboardingCoordinator = onboardingCoordinator;
        _effectiveAppVersion = string.IsNullOrWhiteSpace(appVersionOverride)
            ? PalmaOnboardingBackupCoordinator.CurrentAppVersion
            : appVersionOverride.Trim();

        _pathResolver = new KinshipPathResolver(_packRegistry);
        _memKernel = FamilyMemKernelService.CreateDefault();
        _familyGraph = PalmaSampleFamily.CreateDefaultGraph();

        _ = _memKernel.SeedFamilyPrivacyLocksAsync(_activeLanguageCode, _activePackId);
        foreach (var member in _familyGraph.Members.Where(m => m.IsLiving))
            _ = _memKernel.RecordLivingConsentLockAsync(member.MemberId, member.ConsentStatus, member.VisibilityCircle, member.IsMinor);
        foreach (var vital in _familyGraph.VitalRecords)
            _ = _memKernel.RecordVerifiedVitalFactAsync($"vital.{vital.RecordId}", $"{vital.RecordKind} ({vital.EventDateIso}) · {vital.PlaceName}", vital.ArtifactSha256);
        foreach (var story in _familyGraph.OralStories)
            _ = _memKernel.RecordOralStoryMemoryAsync($"story.{story.StoryId}", story.Segments[0].TranslatedText, story.Title);

        _selectedMember = _familyGraph.Members.First(m => m.MemberId == PalmaSampleFamily.DevakiId);
        _activeKinshipPath = _pathResolver.ResolvePath(_familyGraph, PalmaSampleFamily.MeeraId, PalmaSampleFamily.RaghavanId, "ml-IN");
        _activeOralStory = _familyGraph.OralStories[0];
        _activeGathering = _familyGraph.Gatherings[0];
        _redactionPreview = FamilyPrivacyGuard.BuildRedactionPreview(_familyGraph, VisibilityCircle.ExtendedFamily);

        InitializeNavigation();
        LoadLanguages();
        LoadFeedAndMilestones();
        RefreshQuickSearchResults(string.Empty);
        InitializeOnboardingAndBackupState(evaluateStartupGate);
    }

    /// <summary>
    /// Creates a live cross-platform session (macOS, Windows, Linux, iOS, Android) whose zero-flash
    /// startup gate (<c>StartupRecovery</c> → <c>FirstTimeOnboarding</c> → <c>WhatsNewUpdate</c> → <c>WorkspaceReady</c>)
    /// is evaluated synchronously before mounting the first visual frame.
    /// </summary>
    public static PalmaShellViewModel CreateForLiveSession(string? appDataRoot = null)
    {
        try
        {
            var coordinator = PalmaOnboardingBackupCoordinator.CreateForLiveApp(appDataRoot);
            return new PalmaShellViewModel(coordinator, evaluateStartupGate: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            var fallback = PalmaOnboardingBackupCoordinator.CreateInMemoryPreview();
            var vm = new PalmaShellViewModel(fallback, evaluateStartupGate: false);
            vm.EnterStartupRecovery(PalmaOnboardingBackupCoordinator.BuildCalmRecoveryDescriptor(
                InnvtStartupRecoveryReason.ProfileCorruptOrLocked,
                $"reason=ProfileCorruptOrLocked; appId=com.palma.app; exception={ex.GetType().Name}; message={ex.Message}"));
            return vm;
        }
    }

    public Action? QuitRequestedCallback { get; set; }
    public bool QuitWasRequested { get; private set; }

    public PalmaOnboardingBackupCoordinator OnboardingCoordinator => _onboardingCoordinator;
    public IReadOnlyList<InnvtOnboardingStoryItem> OnboardingStoryItems => PalmaOnboardingBackupCoordinator.DefaultStoryItems;
    public IReadOnlyList<InnvtTermsHighlight> OnboardingTermsHighlights => PalmaOnboardingBackupCoordinator.DefaultTermsHighlights;
    public string OnboardingTermsSummary => PalmaOnboardingBackupCoordinator.DefaultTermsSummary;
    public string OnboardingFullAgreementText => PalmaOnboardingBackupCoordinator.DefaultFullAgreementText;
    public string OnboardingFullTermsUrl => PalmaOnboardingBackupCoordinator.FullTermsUrl;
    public InnvtWhatsNewRelease CurrentWhatsNewRelease => PalmaOnboardingBackupCoordinator.DefaultWhatsNewRelease;
    public string AcceptedTermsVersionDisplay =>
        _onboardingCoordinator.CurrentState.TermsAcceptedVersion ?? PalmaOnboardingBackupCoordinator.CurrentTermsVersion;

    public bool IsWorkspaceVisible => ActiveStartupStage == InnvtStartupStage.Workspace;
    public bool IsCourtyardVisible => !IsWelcomeVisible && ActiveNavId == "courtyard";
    public bool IsTreeVisible => !IsWelcomeVisible && ActiveNavId == "tree";
    public bool IsStoriesVisible => !IsWelcomeVisible && ActiveNavId == "stories";
    public bool IsGatheringsVisible => !IsWelcomeVisible && ActiveNavId == "gatherings";
    public bool IsVaultOrSettingsVisible => !IsWelcomeVisible && (ActiveNavId == "vault" || ActiveNavId == "settings");
    public int CompactFeedColumnSpan => IsCompactViewport ? 2 : 1;
    public bool ReserveMacOsTrafficLightInset => IsDesktopWindowHost && !ShowSimulatedTrafficLights && InnvtWindowChrome.IsMacOSDesktop;

    public string StoryRecordButtonLabel => IsStoryRecording ? "■ Stop & Seal Offline" : "● 04:18 · Save Memory Offline";
    public string MotherTonguePlayLabel => IsMotherTonguePlaying ? "❚❚ Pause Svara-TTS" : "▶ Listen in Mother Tongue (Svara-TTS)";

    partial void OnIsCompactViewportChanged(bool value)
    {
        OnPropertyChanged(nameof(CompactFeedColumnSpan));
    }

    partial void OnActiveStartupStageChanged(InnvtStartupStage value)
    {
        IsStartupRecoveryVisible = value == InnvtStartupStage.StartupRecovery;
        IsFirstRunOnboardingVisible = value == InnvtStartupStage.FirstTimeOnboarding;
        IsWhatsNewVisible = value == InnvtStartupStage.WhatsNew;
        OnPropertyChanged(nameof(IsWorkspaceVisible));
    }

    partial void OnIsFirstRunOnboardingVisibleChanged(bool value)
    {
        OnPropertyChanged(nameof(IsWorkspaceVisible));
    }

    partial void OnIsDesktopWindowHostChanged(bool value)
    {
        OnPropertyChanged(nameof(ReserveMacOsTrafficLightInset));
    }

    partial void OnShowSimulatedTrafficLightsChanged(bool value)
    {
        OnPropertyChanged(nameof(ReserveMacOsTrafficLightInset));
    }

    partial void OnQuickSearchQueryChanged(string value)
    {
        RefreshQuickSearchResults(value);
    }

    partial void OnIsStoryRecordingChanged(bool value)
    {
        OnPropertyChanged(nameof(StoryRecordButtonLabel));
    }

    partial void OnIsMotherTonguePlayingChanged(bool value)
    {
        OnPropertyChanged(nameof(MotherTonguePlayLabel));
    }

    public string ThemeToggleLabel => ActiveTheme == ThemeVariant.Dark ? "Light" : "Dark";
    public string ElderModeLabel => IsElderModeEnabled ? "Elder 1.35x ON" : "Elder 1.35x";
    public string OfflineVaultBadge => IsOptionalE2eeSyncEnabled ? "E2EE CIRCLE SYNC" : "LOCAL-FIRST · AES-256";

    public void SelectSection(string sectionId)
    {
        if (string.IsNullOrWhiteSpace(sectionId))
            return;

        IsWelcomeVisible = string.Equals(sectionId, "welcome", StringComparison.OrdinalIgnoreCase);
        IsSettingsActive = string.Equals(sectionId, "settings", StringComparison.OrdinalIgnoreCase);

        if (!IsWelcomeVisible)
            ActiveNavId = sectionId.ToLowerInvariant();

        ActiveSectionTitle = sectionId.ToLowerInvariant() switch
        {
            "courtyard" => "Family Courtyard",
            "tree" => "Family Tree · Vadakkedath",
            "stories" => "Stories & Roots Studio",
            "gatherings" => "Gatherings & Reunions",
            "vault" => "Vault & Privacy Circles",
            "settings" => "Elder Mode & Languages",
            "welcome" => "Welcome · 22 Languages",
            _ => "Family Courtyard",
        };

        foreach (var item in PrimaryNavItems)
            item.IsActive = string.Equals(item.Id, ActiveNavId, StringComparison.OrdinalIgnoreCase);

        RaiseVisibilityChanged();
    }

    public void SelectLanguage(string languageCode)
    {
        var pack = _packRegistry.GetPack(ActivePackId);
        var desc = pack.Languages.FirstOrDefault(l => string.Equals(l.Code, languageCode, StringComparison.OrdinalIgnoreCase))
            ?? pack.Languages[0];

        ActiveLanguageCode = desc.Code;
        ActiveLanguageDisplay = $"{desc.NativeName} · {desc.Code}";
        ActiveFlowDirection = desc.IsRtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        ActiveKinshipPath = _pathResolver.ResolvePath(
            FamilyGraph,
            PalmaSampleFamily.MeeraId,
            PalmaSampleFamily.RaghavanId,
            desc.Code);
    }

    public void SetElderMode(bool enabled)
    {
        IsElderModeEnabled = enabled;
        ActiveBodyFontSize = enabled ? 18.0 : 13.5;
        ActiveHeadingFontSize = enabled ? 28.0 : 22.0;
        IsSolidGlass = enabled;
        OnPropertyChanged(nameof(ElderModeLabel));
    }

    [RelayCommand]
    private void ToggleTheme()
    {
        ActiveTheme = ActiveTheme == ThemeVariant.Dark ? ThemeVariant.Light : ThemeVariant.Dark;
        OnPropertyChanged(nameof(ThemeToggleLabel));
    }

    [RelayCommand]
    private void ToggleElderMode() => SetElderMode(!IsElderModeEnabled);

    [RelayCommand]
    private void ToggleAskAva()
    {
        IsAskAvaOpen = !IsAskAvaOpen;
        if (IsAskAvaOpen)
        {
            IsRedactionSheetOpen = false;
            IsQuickSearchOpen = false;
        }
    }

    [RelayCommand]
    private void ToggleQuickSearch()
    {
        IsQuickSearchOpen = !IsQuickSearchOpen;
        if (IsQuickSearchOpen)
        {
            IsAskAvaOpen = false;
            IsRedactionSheetOpen = false;
            RefreshQuickSearchResults(QuickSearchQuery);
        }
    }

    [RelayCommand]
    private void ActivateQuickSearchHit(PalmaQuickSearchHit? hit)
    {
        var target = hit ?? QuickSearchResults.FirstOrDefault();
        if (target is not null)
            SelectSection(target.SectionId);
        IsQuickSearchOpen = false;
    }

    [RelayCommand]
    private void OpenRedactionSheet()
    {
        RedactionPreview = FamilyPrivacyGuard.BuildRedactionPreview(FamilyGraph, VisibilityCircle.ExtendedFamily);
        IsRedactionSheetOpen = true;
        IsAskAvaOpen = false;
        IsQuickSearchOpen = false;
    }

    [RelayCommand]
    private void CloseActiveOverlay()
    {
        // First-run onboarding NEVER auto-dismisses via Escape or generic overlay close.
        IsAskAvaOpen = false;
        IsQuickSearchOpen = false;
        IsRedactionSheetOpen = false;
        IsBackupDestinationPickerOpen = false;
        IsBackupSettingsSheetOpen = false;
        IsTermsDialogOpen = false;
    }

    [RelayCommand]
    private void CompleteFirstRunOnboarding(InnvtOnboardingCompletionArgs? args)
    {
        var provider = args?.BackupProvider ?? SelectedBackupProvider;
        var customPath = args is not null ? args.BackupCustomPath : BackupCustomPath;
        var cadence = args?.BackupCadence ?? SelectedBackupCadence;

        if (provider == InnvtBackupProvider.CustomFolder && string.IsNullOrWhiteSpace(customPath))
        {
            provider = InnvtBackupProvider.LocalOnly;
            customPath = null;
        }

        _onboardingCoordinator.CompleteOnboarding(provider, customPath, cadence, _effectiveAppVersion);
        SyncOnboardingAndBackupProperties();

        StartupRoute = InnvtStartupRouteDecision.WorkspaceReady;
        ActiveStartupStage = InnvtStartupStage.Workspace;
        SelectSection("courtyard");
    }

    [RelayCommand]
    private void DismissWhatsNew()
    {
        if (_onboardingCoordinator.CurrentState.OnboardingCompleted)
        {
            _onboardingCoordinator.MarkWhatsNewSeen(_effectiveAppVersion);
        }

        StartupRoute = IsFirstRunOnboardingVisible
            ? InnvtStartupRouteDecision.FirstTimeOnboarding
            : InnvtStartupRouteDecision.WorkspaceReady;
        ActiveStartupStage = IsFirstRunOnboardingVisible
            ? InnvtStartupStage.FirstTimeOnboarding
            : InnvtStartupStage.Workspace;
    }

    [RelayCommand]
    private void OpenWhatsNew()
    {
        IsAskAvaOpen = false;
        IsQuickSearchOpen = false;
        IsRedactionSheetOpen = false;
        IsBackupSettingsSheetOpen = false;
        IsTermsDialogOpen = false;
        ActiveStartupStage = InnvtStartupStage.WhatsNew;
    }

    /// <summary>
    /// Enters the calm single-surface Wave 36 zero-garbage <c>InnvtStartupRecoveryHost</c> stage
    /// while hiding workspace panes cleanly, keeping technical details collapsed by default, and
    /// surfacing only calm non-destructive recovery actions.
    /// </summary>
    public void EnterStartupRecovery(PalmaStartupRecoveryDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        StartupRecoveryReason = descriptor.Reason;
        StartupRecoveryTitle = descriptor.ErrorTitle;
        StartupRecoverySummary = descriptor.ErrorSummary;
        StartupRecoveryDiagnostics = descriptor.DetailDiagnostics;
        CanRetryStartupRecovery = descriptor.CanRetry;
        CanRestoreFromBackup = descriptor.CanRestoreFromBackup;
        StartupRecoveryBackupPreview = descriptor.BackupSummaryPreview;
        StartupRecoveryBackupSourcePath = descriptor.BackupSourcePath;
        StartupRecoveryStatusMessage = null;
        IsStartupRecoveryBusy = false;
        StartupRecoveryBusyMessage = null;
        ActiveStartupStage = InnvtStartupStage.StartupRecovery;
    }

    /// <summary>
    /// Maps a Wave 35/36 <see cref="InnvtDatabaseMigrationReport"/> directly into calm zero-garbage
    /// startup recovery (including <see cref="InnvtStartupRecoveryReason.DowngradeRequired"/> and
    /// <see cref="InnvtStartupRecoveryReason.MigrationFailedRestored"/>).
    /// </summary>
    public void EnterStartupRecoveryForMigrationReport(InnvtDatabaseMigrationReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var discoveredBackup = _onboardingCoordinator.DiscoverLatestBackup();
        var descriptor = PalmaOnboardingBackupCoordinator.BuildRecoveryDescriptorForMigrationReport(
            report,
            discoveredBackup);
        EnterStartupRecovery(descriptor);
    }

    [RelayCommand]
    private void RetryStartupRecovery()
    {
        if (!CanRetryStartupRecovery)
        {
            return;
        }

        if (_onboardingCoordinator.TryVerifyStartupStorage(out var recovery) || recovery is null)
        {
            StartupRecoveryStatusMessage = null;
            StartupRecoveryDiagnostics = null;
            RouteFromOnboardingGate();
            return;
        }

        StartupRecoveryReason = recovery.Reason;
        StartupRecoveryTitle = recovery.ErrorTitle;
        StartupRecoverySummary = recovery.ErrorSummary;
        StartupRecoveryDiagnostics = recovery.DetailDiagnostics;
        CanRetryStartupRecovery = recovery.CanRetry;
        CanRestoreFromBackup = recovery.CanRestoreFromBackup;
        StartupRecoveryBackupPreview = recovery.BackupSummaryPreview;
        StartupRecoveryBackupSourcePath = recovery.BackupSourcePath;
        StartupRecoveryStatusMessage = "We still couldn't open your saved family space. Your files remain untouched.";
        ActiveStartupStage = InnvtStartupStage.StartupRecovery;
    }

    [RelayCommand]
    private void RestoreFromBackup()
    {
        if (!CanRestoreFromBackup)
        {
            return;
        }

        IsStartupRecoveryBusy = true;
        StartupRecoveryBusyMessage = "Verifying and restoring your encrypted family backup…";
        try
        {
            var restored = _onboardingCoordinator.TryRestoreFromBackup(
                StartupRecoveryBackupSourcePath,
                out var restoreMessage);

            if (!restored)
            {
                StartupRecoveryStatusMessage = restoreMessage;
                ActiveStartupStage = InnvtStartupStage.StartupRecovery;
                return;
            }

            BackupOperationStatus = restoreMessage;
            if (_onboardingCoordinator.TryVerifyStartupStorage(out _))
            {
                StartupRecoveryDiagnostics = null;
                StartupRecoveryStatusMessage = null;
                SyncOnboardingAndBackupProperties();
                RouteFromOnboardingGate();
                return;
            }

            StartupRecoveryStatusMessage = restoreMessage;
            ActiveStartupStage = InnvtStartupStage.StartupRecovery;
        }
        finally
        {
            IsStartupRecoveryBusy = false;
            StartupRecoveryBusyMessage = null;
        }
    }

    [RelayCommand]
    private void QuitApplication()
    {
        QuitWasRequested = true;
        QuitRequestedCallback?.Invoke();
    }

    [RelayCommand]
    private void OpenBackupSettings()
    {
        DetectedBackupLocations = _onboardingCoordinator.DetectBackupLocations();
        SyncOnboardingAndBackupProperties();
        PendingBackupProvider = SelectedBackupProvider;
        PendingBackupCadence = SelectedBackupCadence;
        IsBackupDestinationPickerOpen = false;
        IsAskAvaOpen = false;
        IsQuickSearchOpen = false;
        IsRedactionSheetOpen = false;
        IsTermsDialogOpen = false;
        IsWhatsNewVisible = false;
        IsBackupSettingsSheetOpen = true;
    }

    /// <summary>
    /// Prepares a Wave 38 live destination migration coordinator and canonical request backed by
    /// Palma's SQLCipher snapshot transfer adapter and atomic preference commit callback.
    /// </summary>
    public (InnvtBackupDestinationMigrationCoordinator Coordinator, InnvtBackupMigrationRequest Request) PrepareBackupDestinationMigration(
        InnvtBackupDestinationChangeRequestedArgs args,
        string? explicitPassphrase = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        var adapter = _onboardingCoordinator.CreateSnapshotTransferAdapter(
            seedGraphSupplier: () => FamilyGraph,
            explicitPassphrase: explicitPassphrase);
        var keyFingerprint = adapter.ComputeActiveKeyFingerprintSha256();
        var coordinator = _onboardingCoordinator.CreateDestinationMigrationCoordinator(adapter: adapter);
        var request = _onboardingCoordinator.BuildBackupMigrationRequest(
            targetProvider: args.TargetProvider,
            targetCustomFolderPath: args.CustomFolderPath,
            targetCadence: args.Cadence,
            oldDisposition: args.OldDisposition,
            keyFingerprintSha256: keyFingerprint,
            conflictResolution: InnvtBackupTargetConflictResolution.Prompt,
            appVersion: _effectiveAppVersion);
        return (coordinator, request);
    }

    /// <summary>
    /// Runs an immediate encrypted SQLCipher backup ("Back up now") into the active destination
    /// and updates Settings metadata and status banner cleanly.
    /// </summary>
    public async Task<InnvtBackupMigrationResult> RunImmediateBackupNowAsync(
        string? explicitPassphrase = null,
        CancellationToken cancellationToken = default)
    {
        var result = await _onboardingCoordinator.RunImmediateEncryptedBackupAsync(
            seedGraphSupplier: () => FamilyGraph,
            explicitPassphrase: explicitPassphrase,
            appVersion: _effectiveAppVersion,
            cancellationToken: cancellationToken).ConfigureAwait(true);
        ApplyBackupMigrationResult(result);
        return result;
    }

    /// <summary>
    /// Synchronizes Settings summary, active directory path, last verified backup timestamp/size,
    /// and plain-English status copy after a live destination switch or immediate backup finishes.
    /// </summary>
    public void ApplyBackupMigrationResult(InnvtBackupMigrationResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        LastBackupMigrationResult = result;
        SyncOnboardingAndBackupProperties();
        if (result.CommittedManifest is { } manifest)
        {
            LastBackupUtc = manifest.CreatedUtc;
            LastBackupSizeBytes = manifest.Files.Sum(static f => f.SizeBytes);
        }

        var (title, detail, _) = InnvtBackupDestinationSettingsView.FormatMigrationOutcome(result);
        BackupOperationStatus = $"{title}: {detail}";
    }

    [RelayCommand]
    private void SaveBackupPreference()
    {
        if (SelectedBackupProvider == InnvtBackupProvider.CustomFolder && string.IsNullOrWhiteSpace(BackupCustomPath))
        {
            BackupOperationStatus = "Please enter or choose a folder path for Custom Folder backups, or pick This Device Only.";
            return;
        }

        _onboardingCoordinator.UpdateBackupPreference(SelectedBackupProvider, BackupCustomPath, SelectedBackupCadence);
        SyncOnboardingAndBackupProperties();
        BackupOperationStatus = $"Backup destination saved: {ActiveBackupSummary} · CNSA 2.0 INNVTKE1 ready.";
        IsBackupSettingsSheetOpen = false;
    }

    [RelayCommand]
    private void ResetBackupToLocalOnly()
    {
        SelectedBackupProvider = InnvtBackupProvider.LocalOnly;
        BackupCustomPath = null;
        _onboardingCoordinator.UpdateBackupPreference(InnvtBackupProvider.LocalOnly, null, SelectedBackupCadence);
        SyncOnboardingAndBackupProperties();
        BackupOperationStatus = $"Backup destination set to {ActiveBackupSummary} · CNSA 2.0 INNVTKE1 ready.";
        IsBackupSettingsSheetOpen = false;
    }

    [RelayCommand]
    private void OpenTermsDialog()
    {
        IsAskAvaOpen = false;
        IsQuickSearchOpen = false;
        IsRedactionSheetOpen = false;
        IsBackupSettingsSheetOpen = false;
        IsWhatsNewVisible = false;
        IsSettingsFullTermsDocumentVisible = false;
        IsTermsDialogOpen = true;
    }

    [RelayCommand]
    private void ToggleSettingsFullTermsDocument()
    {
        IsSettingsFullTermsDocumentVisible = !IsSettingsFullTermsDocumentVisible;
    }

    [RelayCommand]
    private void CloseTermsDialog()
    {
        IsSettingsFullTermsDocumentVisible = false;
        IsTermsDialogOpen = false;
    }

    [RelayCommand]
    private void SelectQuickLanguage(string? languageCode)
    {
        if (!string.IsNullOrWhiteSpace(languageCode))
        {
            SelectLanguage(languageCode);
        }
    }

    [RelayCommand]
    private void CreatePqcBackupSnapshot()
    {
        var writeResult = _onboardingCoordinator.WriteSelfSignedPqcBackupSnapshot(
            FamilyGraph,
            exportAudience: VisibilityCircle.ExtendedFamily,
            scrubLivingRelatives: ScrubLivingOnExport,
            appVersion: _effectiveAppVersion);

        var providerName = PalmaOnboardingBackupCoordinator.FormatProviderDisplayName(writeResult.Provider);
        var fallbackNote = writeResult.FellBackToLocalDevice ? " (local device fallback)" : string.Empty;
        BackupOperationStatus =
            $"Sealed CNSA 2.0 INNVTKE1 + ML-DSA-87 backup ({PalmaPqcBackupService.SignatureContext}) → {providerName}{fallbackNote} · " +
            $"{RedactionPreview.LivingMinorsProtectedCount} living minors scrubbed · SHA-512 {writeResult.Archive.CiphertextSha512Hex[..12]}…";
        ExportStatusMessage = BackupOperationStatus;
    }

    [RelayCommand]
    private void OpenSettings() => SelectSection("settings");

    [RelayCommand]
    private void OpenVault() => SelectSection("vault");

    [RelayCommand]
    private void ToggleStoryRecording()
    {
        IsStoryRecording = !IsStoryRecording;
        OralStudioStatus = IsStoryRecording
            ? "Recording offline into AES-256 Family Vault · Omnilingual-ASR-v2 ready · 0 cloud bytes"
            : "Memory sealed offline in AES-256 Vault · Original voice untouched · MemKernel Ring [A]";
    }

    [RelayCommand]
    private void ToggleMotherTonguePlayback()
    {
        IsMotherTonguePlaying = !IsMotherTonguePlaying;
        OralStudioStatus = IsMotherTonguePlaying
            ? "Playing offline via Svara-TTS · Malayalam voice + English subtitles (1.0x)"
            : "Playback paused · 100% offline · Original voice untouched · MemKernel Ring [A]";
    }

    [RelayCommand]
    private void OpenWelcome() => SelectSection("welcome");

    [RelayCommand]
    private void OpenTree() => SelectSection("tree");

    [RelayCommand]
    private void OpenStories() => SelectSection("stories");

    [RelayCommand]
    private void OpenGatherings() => SelectSection("gatherings");

    [RelayCommand]
    private void EnterCourtyard() => SelectSection("courtyard");

    [RelayCommand]
    private void PreviewGedcomExport()
    {
        var ged = Gedcom7Serializer.ExportGedcom7(FamilyGraph, VisibilityCircle.ExtendedFamily, ScrubLivingOnExport);
        ExportStatusMessage =
            $"GEDCOM 7.0 generated locally ({ged.Length} chars, 0 network bytes) · {RedactionPreview.LivingMinorsProtectedCount} minors guardian-locked, {RedactionPreview.UnconsentedOrRevokedMaskedCount} living masked.";
    }

    [RelayCommand]
    private async Task SendAskAvaAsync()
    {
        if (string.IsNullOrWhiteSpace(AskAvaPrompt))
            return;

        var prompt = AskAvaPrompt.Trim();
        var brief = await _memKernel.BuildFamilyArchivistBriefAsync(prompt, tokenBudget: 800);
        AskAvaResponse =
            $"MemKernel Brief ({brief.UserRules.Length} [U] locks · {brief.ToolFacts.Length} [T] vital records · {brief.AssistantNotes.Length} [A] oral stories):\n" +
            $"For \"{prompt}\" — {ActiveKinshipPath.NativeTitle} ({ActiveKinshipPath.RomanizedTitle}) connects via {ActiveKinshipPath.Steps.Length} verified nodes; living minors remain protected under Ring [U]. (100% offline)";
        AskAvaPrompt = string.Empty;
    }

    private void InitializeNavigation()
    {
        PrimaryNavItems.Add(new SpatialNavItem { Id = "courtyard", Label = "Courtyard", IconId = "home", Badge = "4", IsActive = true });
        PrimaryNavItems.Add(new SpatialNavItem { Id = "tree", Label = "Family Tree", IconId = "connected-nodes", Badge = FamilyGraph.Members.Length.ToString() });
        PrimaryNavItems.Add(new SpatialNavItem { Id = "stories", Label = "Stories & Roots", IconId = "book", Badge = FamilyGraph.OralStories.Length.ToString() });
        PrimaryNavItems.Add(new SpatialNavItem { Id = "gatherings", Label = "Gatherings", IconId = "calendar", Badge = "3" });
        PrimaryNavItems.Add(new SpatialNavItem { Id = "vault", Label = "Vault & Circles", IconId = "shield", Badge = "AES" });

        CollectionItems.Add(new SpatialCollectionItem { Id = "br-maternal", Label = "Vadakkedath (Maternal)", Meta = "28" });
        CollectionItems.Add(new SpatialCollectionItem { Id = "br-paternal", Label = "Kizhakkedath (Paternal)", Meta = "20" });
        CollectionItems.Add(new SpatialCollectionItem { Id = "br-household", Label = "Close Household", Meta = "6" });
        CollectionItems.Add(new SpatialCollectionItem { Id = "br-onam", Label = "Onam Reunion 2026", Meta = "64" });
    }

    private void LoadLanguages()
    {
        var india = _packRegistry.GetIndiaPack();
        foreach (var lang in india.Languages)
            AvailableLanguages.Add(lang);
    }

    private void LoadFeedAndMilestones()
    {
        RecentMemories.Add(new CourtyardFeedItem(
            "story-monsoon-1956", "ORAL HISTORY", "[A] ORAL MEMORY", "Malayalam → EN · 4m 18s",
            "Ammamma Devaki’s Monsoon Courtyard Story (Thrissur, 1956)",
            "Original voice preserved · Omnilingual-ASR-v2 transcript + Sarvam translation · Linked to 5 relatives",
            FamilyTrustRing.OralMemoryOrDraft));

        RecentMemories.Add(new CourtyardFeedItem(
            "vr-deed-1948", "ARCHIVAL RECORD", "[T] VERIFIED VITAL", "Patram1.5 OCR · SHA-256 Sealed",
            "1948 Thrissur Ancestral Deed & Birth Registry — Krishnan Nair",
            "Confirmed lifespan (1912–1994) · Vadakkedath Matrilineal Lineage · Protected from anecdotal overwrites",
            FamilyTrustRing.VerifiedVitalRecord));

        RecentMemories.Add(new CourtyardFeedItem(
            "reunion-onam-2026", "UPCOMING REUNION", "EXTENDED FAMILY", "Aug 26, 2026 · Kochi, Kerala",
            "Vadakkedath Onam Family Reunion & Ammamma’s 80th Tribute",
            "64 RSVPs across 4 branches · Elder wheelchair & diet checklist synced · EXIF GPS auto-stripped",
            FamilyTrustRing.UserPrivacyLock));

        RecentMemories.Add(new CourtyardFeedItem(
            "story-recipe-ada", "HEIRLOOM RECIPE", "[A] ORAL MEMORY", "Voice Walkthrough · Onam Sadya",
            "Traditional Palakkad Ada Pradhaman — Handed Down 3 Generations",
            "Handwritten Malayalam card OCR + 2m 10s elder cooking tips · Shared with Branch Circle",
            FamilyTrustRing.OralMemoryOrDraft));

        foreach (var m in KeepsakeAndGatheringService.DeriveConsentAwareMilestones(FamilyGraph))
            UpcomingMilestones.Add(m);
    }

    private void RefreshQuickSearchResults(string query)
    {
        QuickSearchResults.Clear();
        var term = (query ?? string.Empty).Trim();

        var candidates = new List<PalmaQuickSearchHit>();
        foreach (var member in FamilyGraph.Members)
        {
            var isPrivate = member.IsMinor || member.ConsentStatus is LivingConsentStatus.PrivateDraft or LivingConsentStatus.ConsentRevoked;
            var badge = member.IsMinor ? "TREE · MINOR [U]" : isPrivate ? "TREE · PRIVATE [U]" : "TREE · MEMBER";
            candidates.Add(new PalmaQuickSearchHit(
                "tree",
                badge,
                member.FullNameLatin,
                $"{member.FullNameNative} · {member.AncestralHouse} · {member.BirthPlace}"));
        }

        foreach (var story in FamilyGraph.OralStories)
        {
            candidates.Add(new PalmaQuickSearchHit(
                "stories",
                "ORAL STORY [A]",
                story.Title,
                $"{story.SourceLanguageCode} → {story.TargetLanguageCode} · {story.DurationLabel}"));
        }

        foreach (var vital in FamilyGraph.VitalRecords)
        {
            candidates.Add(new PalmaQuickSearchHit(
                "vault",
                "VERIFIED VITAL [T]",
                $"{vital.RecordKind} · {vital.PlaceName}",
                $"{vital.EventDateIso} · {vital.CitationText}"));
        }

        foreach (var gathering in FamilyGraph.Gatherings)
        {
            candidates.Add(new PalmaQuickSearchHit(
                "gatherings",
                "GATHERING",
                gathering.Title,
                $"{gathering.VenueName}, {gathering.CityRegion} · {gathering.BranchRsvps.Sum(b => b.AttendingCount)} Attending"));
        }

        var matches = string.IsNullOrEmpty(term)
            ? candidates.Take(6)
            : candidates.Where(c =>
                c.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                c.Subtitle.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                c.Badge.Contains(term, StringComparison.OrdinalIgnoreCase)).Take(8);

        foreach (var hit in matches)
            QuickSearchResults.Add(hit);
    }

    public ValueTask DisposeAsync() => _memKernel.DisposeAsync();

    private void InitializeOnboardingAndBackupState(bool evaluateStartupGate)
    {
        // Wave 38 Startup Recovery: clean any orphaned migration staging / interrupted journal
        // before evaluating the zero-flash startup gate (no-op when no journal exists).
        if (evaluateStartupGate && !string.IsNullOrWhiteSpace(_onboardingCoordinator.StateDirectory))
        {
            try
            {
                LastInterruptedBackupRecoveryReport = _onboardingCoordinator
                    .RecoverInterruptedBackupMigrationAsync()
                    .GetAwaiter()
                    .GetResult();
            }
            catch
            {
                // Best-effort startup recovery scan never blocks the calm startup gate.
            }
        }

        DetectedBackupLocations = _onboardingCoordinator.DetectBackupLocations();
        SyncOnboardingAndBackupProperties();

        if (!evaluateStartupGate)
        {
            StartupRoute = InnvtStartupRouteDecision.WorkspaceReady;
            ActiveStartupStage = InnvtStartupStage.Workspace;
            return;
        }

        if (!_onboardingCoordinator.TryVerifyStartupStorage(out var recovery) && recovery is not null)
        {
            EnterStartupRecovery(recovery);
            return;
        }

        RouteFromOnboardingGate();
    }

    private void RouteFromOnboardingGate()
    {
        var route = _onboardingCoordinator.EvaluateStartupRoute(_effectiveAppVersion, hasReleaseHighlights: true);
        StartupRoute = route;
        ActiveStartupStage = route switch
        {
            InnvtStartupRouteDecision.FirstTimeOnboarding => InnvtStartupStage.FirstTimeOnboarding,
            InnvtStartupRouteDecision.WhatsNewUpdate => InnvtStartupStage.WhatsNew,
            _ => InnvtStartupStage.Workspace,
        };
    }

    private void SyncOnboardingAndBackupProperties()
    {
        var state = _onboardingCoordinator.CurrentState;
        SelectedBackupProvider = state.BackupProvider;
        BackupCustomPath = state.BackupCustomPath;
        SelectedBackupCadence = state.BackupCadence;
        PendingBackupProvider = state.BackupProvider;
        PendingBackupCadence = state.BackupCadence;

        var providerName = PalmaOnboardingBackupCoordinator.FormatProviderDisplayName(state.BackupProvider);
        ActiveBackupSummary = state.BackupProvider == InnvtBackupProvider.LocalOnly
            ? $"{providerName} · Local Vault"
            : $"{providerName} · {state.BackupCadence}";

        var (resolvedDir, fellBack) = _onboardingCoordinator.ResolveActiveBackupDirectoryWithFallback();
        ActiveBackupDirectoryPath = resolvedDir;
        ActiveBackupDirectoryPreview = fellBack
            ? $"{resolvedDir} (local device fallback until cloud folder is mounted)"
            : resolvedDir;

        var (lastUtc, lastBytes) = _onboardingCoordinator.ReadActiveBackupManifestSummary();
        if (lastUtc is not null)
        {
            LastBackupUtc = lastUtc;
            LastBackupSizeBytes = lastBytes;
        }

        OnPropertyChanged(nameof(AcceptedTermsVersionDisplay));
    }

    private void RaiseVisibilityChanged()
    {
        OnPropertyChanged(nameof(IsCourtyardVisible));
        OnPropertyChanged(nameof(IsTreeVisible));
        OnPropertyChanged(nameof(IsStoriesVisible));
        OnPropertyChanged(nameof(IsGatheringsVisible));
        OnPropertyChanged(nameof(IsVaultOrSettingsVisible));
    }
}
