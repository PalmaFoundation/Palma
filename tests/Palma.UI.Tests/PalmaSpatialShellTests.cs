// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Innvt.Framework.Abstractions.Lifecycle;
using Innvt.Framework.Abstractions.Onboarding;
using Innvt.Framework.Avalonia.Controls;
using Innvt.Framework.Avalonia.Controls.Onboarding;
using Innvt.Framework.Avalonia.Presentation;
using SkiaSharp;
using Palma.Core.Services;
using Palma.Desktop;
using Palma.Infrastructure.Storage;
using Palma.UI.ViewModels;
using Palma.UI.Views;

namespace Palma.UI.Tests;

public sealed class PalmaSpatialShellTests
{
    private static string ResolveArtifactsParityDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Palma.slnx")))
            {
                var workspaceRoot = Path.GetFullPath(Path.Combine(dir.FullName, "..", ".."));
                var outDir = Path.Combine(workspaceRoot, "artifacts", "visual-parity-phase2");
                Directory.CreateDirectory(outDir);
                return outDir;
            }
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate Palma.slnx workspace root.");
    }

    private static void AssertNonBlankVisual(SKBitmap bmp, string label)
    {
        var uniqueColors = new HashSet<uint>();
        var stepX = Math.Max(1, bmp.Width / 40);
        var stepY = Math.Max(1, bmp.Height / 40);
        for (var y = 0; y < bmp.Height; y += stepY)
        {
            for (var x = 0; x < bmp.Width; x += stepX)
            {
                uniqueColors.Add((uint)bmp.GetPixel(x, y));
            }
        }
        Assert.True(uniqueColors.Count >= 12, $"{label} rendered too few distinct colors ({uniqueColors.Count}); expected rich Heritage Maroon glass UI.");
    }

    [Fact]
    public void Desktop_Dark_Light_Tree_OralStudio_Mobile_And_Elder_RTL_Urdu_Render_At_Retina_2x()
    {
        HeadlessAvaloniaHarness.EnsureInitialized();

        var outDir = ResolveArtifactsParityDir();
        var vm = new PalmaShellViewModel();
        var view = new MainShellView { DataContext = vm };

        // 1. Desktop Dark Courtyard Home (D01)
        using (var darkBmp = HeadlessAvaloniaHarness.RenderRetina2xToPng(
            view, 1280, 800, ThemeVariant.Dark, Path.Combine(outDir, "01-desktop-courtyard-dark-2x.png")))
        {
            Assert.Equal(2560, darkBmp.Width);
            Assert.Equal(1600, darkBmp.Height);
            AssertNonBlankVisual(darkBmp, "Desktop Dark Courtyard");
        }

        // 2. Desktop Light Courtyard Home (D02)
        vm.ToggleThemeCommand.Execute(null);
        using (var lightBmp = HeadlessAvaloniaHarness.RenderRetina2xToPng(
            view, 1280, 800, ThemeVariant.Light, Path.Combine(outDir, "02-desktop-courtyard-light-2x.png")))
        {
            Assert.Equal(2560, lightBmp.Width);
            Assert.Equal(1600, lightBmp.Height);
            AssertNonBlankVisual(lightBmp, "Desktop Light Courtyard");
        }

        // 3. Desktop Dark Interactive Family Tree & Valyachan Kinship Resolver (D03)
        vm.ToggleThemeCommand.Execute(null);
        vm.SelectSection("tree");
        Assert.True(vm.IsTreeVisible);
        using (var treeBmp = HeadlessAvaloniaHarness.RenderRetina2xToPng(
            view, 1280, 800, ThemeVariant.Dark, Path.Combine(outDir, "03-desktop-family-tree-dark-2x.png")))
        {
            Assert.Equal(2560, treeBmp.Width);
            AssertNonBlankVisual(treeBmp, "Desktop Dark Family Tree");
        }

        // 4. Desktop Dark Offline Oral History Studio (D05)
        vm.SelectSection("stories");
        Assert.True(vm.IsStoriesVisible);
        using (var storyBmp = HeadlessAvaloniaHarness.RenderRetina2xToPng(
            view, 1280, 800, ThemeVariant.Dark, Path.Combine(outDir, "04-desktop-oral-history-studio-dark-2x.png")))
        {
            Assert.Equal(2560, storyBmp.Width);
            AssertNonBlankVisual(storyBmp, "Desktop Dark Oral History Studio");
        }

        // 5. Mobile 393x852 Compact VisionOS 50px Ornament (M01)
        vm.ShowSimulatedTrafficLights = false;
        vm.SelectSection("courtyard");
        using (var mobileBmp = HeadlessAvaloniaHarness.RenderRetina2xToPng(
            view, 393, 852, ThemeVariant.Dark, Path.Combine(outDir, "05-mobile-ornament-393x852-dark-2x.png")))
        {
            Assert.Equal(786, mobileBmp.Width);
            Assert.Equal(1704, mobileBmp.Height);
            Assert.True(vm.IsCompactViewport);
            AssertNonBlankVisual(mobileBmp, "Mobile 393x852 Dark Ornament");
        }

        // 6. Elder-Friendly 1.35x Large Type + Live RTL Urdu FlowDirection Light Mode (S03)
        vm.ShowSimulatedTrafficLights = true;
        vm.SetElderMode(true);
        vm.SelectLanguage("ur-IN");
        Assert.Equal(FlowDirection.RightToLeft, vm.ActiveFlowDirection);
        Assert.Equal(18.0, vm.ActiveBodyFontSize);
        vm.SelectSection("stories");
        vm.ToggleThemeCommand.Execute(null);
        using (var rtlBmp = HeadlessAvaloniaHarness.RenderRetina2xToPng(
            view, 1280, 800, ThemeVariant.Light, Path.Combine(outDir, "06-desktop-elder-rtl-urdu-light-2x.png")))
        {
            Assert.Equal(2560, rtlBmp.Width);
            AssertNonBlankVisual(rtlBmp, "Desktop Light Elder 1.35x RTL Urdu");
        }

        vm.SetElderMode(false);
        vm.SelectLanguage("ml-IN");
        Assert.Equal(FlowDirection.LeftToRight, vm.ActiveFlowDirection);
    }

    [Fact]
    public void PalmaDesktopApp_Wave31_Identity_TrafficLight_QuickSearch_And_OralStudio_Work()
    {
        HeadlessAvaloniaHarness.EnsureInitialized();
        var app = new PalmaDesktopApp();
        app.Initialize();
        InnvtApplicationConfigurator.VerifyConfigured(app);
        Assert.Equal("Palma", app.Name);
        Assert.Equal(3, app.Resources.MergedDictionaries.Count);
        Assert.Equal(5, app.Styles.Count);

        var vm = new PalmaShellViewModel();
        Assert.False(vm.ReserveMacOsTrafficLightInset); // false in mobile/headless preview
        vm.IsDesktopWindowHost = true;
        vm.ShowSimulatedTrafficLights = false;
        Assert.Equal(InnvtWindowChrome.IsMacOSDesktop, vm.ReserveMacOsTrafficLightInset);

        // Quick Search live filter + jump navigation
        vm.ToggleQuickSearchCommand.Execute(null);
        Assert.True(vm.IsQuickSearchOpen);
        vm.QuickSearchQuery = "Reunion";
        Assert.NotEmpty(vm.QuickSearchResults);
        vm.ActivateQuickSearchHitCommand.Execute(null);
        Assert.False(vm.IsQuickSearchOpen);
        Assert.Equal("gatherings", vm.ActiveNavId);

        // Oral History Studio interactive commands
        vm.ToggleStoryRecordingCommand.Execute(null);
        Assert.True(vm.IsStoryRecording);
        vm.ToggleMotherTonguePlaybackCommand.Execute(null);
        Assert.True(vm.IsMotherTonguePlaying);
    }

    [Fact]
    public void Wave33_ZeroFlash_FirstRun_Onboarding_BackupChoice_WhatsNew_And_Settings_ReEntry_Work()
    {
        HeadlessAvaloniaHarness.EnsureInitialized();

        var tempRoot = Path.Combine(Path.GetTempPath(), $"palma-ui-wave33-{Guid.NewGuid():N}");
        var stateDir = Path.Combine(tempRoot, "state");
        var vaultRoot = Path.Combine(tempRoot, "vault");
        var outDir = ResolveArtifactsParityDir();

        try
        {
            // 1. FirstRun startup state: zero-flash (workspace hidden), persistent (never auto-dismisses!)
            var coordinator = PalmaOnboardingBackupCoordinator.CreateForDirectory(stateDir, vaultRoot);
            var firstRunVm = new PalmaShellViewModel(coordinator, evaluateStartupGate: true);
            Assert.Equal(InnvtStartupRouteDecision.FirstTimeOnboarding, firstRunVm.StartupRoute);
            Assert.True(firstRunVm.IsFirstRunOnboardingVisible);
            Assert.False(firstRunVm.IsWorkspaceVisible);
            Assert.False(firstRunVm.IsWhatsNewVisible);

            // Closing transient overlays MUST NOT dismiss first-run onboarding
            firstRunVm.CloseActiveOverlayCommand.Execute(null);
            Assert.True(firstRunVm.IsFirstRunOnboardingVisible);
            Assert.False(firstRunVm.IsWorkspaceVisible);

            var view = new MainShellView { DataContext = firstRunVm };
            Assert.Equal(InnvtOnboardingStep.Welcome, view.OnboardingHost.CurrentStep);

            using (var welcomeBmp = HeadlessAvaloniaHarness.RenderRetina2xToPng(
                view, 1280, 800, ThemeVariant.Dark, Path.Combine(outDir, "07-wave33-onboarding-welcome-dark-2x.png")))
            {
                Assert.Equal(2560, welcomeBmp.Width);
                AssertNonBlankVisual(welcomeBmp, "Wave 33 Desktop Dark Onboarding Welcome");
            }

            // Step 2: WhatsApp-style Backup Choice on Mobile 393x852
            view.OnboardingHost.CurrentStep = InnvtOnboardingStep.Backup;
            using (var backupMobileBmp = HeadlessAvaloniaHarness.RenderRetina2xToPng(
                view, 393, 852, ThemeVariant.Dark, Path.Combine(outDir, "08-wave33-onboarding-backup-mobile-2x.png")))
            {
                Assert.Equal(786, backupMobileBmp.Width);
                AssertNonBlankVisual(backupMobileBmp, "Wave 33 Mobile Dark Backup Choice");
            }

            // Complete onboarding -> WorkspaceReady
            firstRunVm.CompleteFirstRunOnboardingCommand.Execute(
                new InnvtOnboardingCompletionArgs(
                    InnvtBackupProvider.LocalOnly,
                    BackupCustomPath: null,
                    InnvtBackupCadence.Daily,
                    TermsAccepted: true));
            Assert.False(firstRunVm.IsFirstRunOnboardingVisible);
            Assert.True(firstRunVm.IsWorkspaceVisible);
            Assert.Equal(InnvtStartupRouteDecision.WorkspaceReady, firstRunVm.StartupRoute);

            // 2. Version bump to 0.2.0 -> UpdateWhatsNew shown ONCE inside exclusive StartupGateOverlayHost
            var bumpedCoordinator = PalmaOnboardingBackupCoordinator.CreateForDirectory(stateDir, vaultRoot);
            var whatsNewVm = new PalmaShellViewModel(bumpedCoordinator, evaluateStartupGate: true, appVersionOverride: "0.2.0");
            Assert.Equal(InnvtStartupRouteDecision.WhatsNewUpdate, whatsNewVm.StartupRoute);
            Assert.Equal(InnvtStartupStage.WhatsNew, whatsNewVm.ActiveStartupStage);
            Assert.False(whatsNewVm.IsFirstRunOnboardingVisible);
            Assert.False(whatsNewVm.IsWorkspaceVisible);
            Assert.True(whatsNewVm.IsWhatsNewVisible);

            var whatsNewView = new MainShellView { DataContext = whatsNewVm };
            using (var whatsNewBmp = HeadlessAvaloniaHarness.RenderRetina2xToPng(
                whatsNewView, 1280, 800, ThemeVariant.Dark, Path.Combine(outDir, "09-wave33-whatsnew-dark-2x.png")))
            {
                Assert.Equal(2560, whatsNewBmp.Width);
                AssertNonBlankVisual(whatsNewBmp, "Wave 33 Desktop Dark What's New Dialog");
            }

            whatsNewVm.DismissWhatsNewCommand.Execute(null);
            Assert.False(whatsNewVm.IsWhatsNewVisible);
            Assert.Equal(InnvtStartupRouteDecision.WorkspaceReady, whatsNewVm.StartupRoute);

            // Subsequent launch on 0.2.0 enters Ready directly with zero What's New flash
            var steadyCoordinator = PalmaOnboardingBackupCoordinator.CreateForDirectory(stateDir, vaultRoot);
            var steadyVm = new PalmaShellViewModel(steadyCoordinator, evaluateStartupGate: true, appVersionOverride: "0.2.0");
            Assert.Equal(InnvtStartupRouteDecision.WorkspaceReady, steadyVm.StartupRoute);
            Assert.False(steadyVm.IsFirstRunOnboardingVisible);
            Assert.False(steadyVm.IsWhatsNewVisible);
            Assert.True(steadyVm.IsWorkspaceVisible);

            // 3. Settings Re-Entry: Backup Destination, PQC INNVTKE1 backup, What's New, and Terms
            steadyVm.OpenBackupSettingsCommand.Execute(null);
            Assert.True(steadyVm.IsBackupSettingsSheetOpen);
            steadyVm.SelectedBackupCadence = InnvtBackupCadence.Weekly;
            steadyVm.SaveBackupPreferenceCommand.Execute(null);
            Assert.False(steadyVm.IsBackupSettingsSheetOpen);
            Assert.Equal(InnvtBackupCadence.Weekly, steadyVm.OnboardingCoordinator.CurrentState.BackupCadence);

            steadyVm.CreatePqcBackupSnapshotCommand.Execute(null);
            Assert.Contains("INNVTKE1", steadyVm.BackupOperationStatus, StringComparison.Ordinal);
            Assert.Contains("ML-DSA-87", steadyVm.BackupOperationStatus, StringComparison.Ordinal);

            steadyVm.OpenWhatsNewCommand.Execute(null);
            Assert.True(steadyVm.IsWhatsNewVisible);
            steadyVm.DismissWhatsNewCommand.Execute(null);
            Assert.False(steadyVm.IsWhatsNewVisible);

            steadyVm.OpenTermsDialogCommand.Execute(null);
            Assert.True(steadyVm.IsTermsDialogOpen);
            steadyVm.CloseTermsDialogCommand.Execute(null);
            Assert.False(steadyVm.IsTermsDialogOpen);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void Wave34_Calm_SingleSurface_StartupRecovery_Hides_Workspace_Keeps_Diagnostics_Collapsed_And_Resets_To_FirstRun()
    {
        HeadlessAvaloniaHarness.EnsureInitialized();

        var tempRoot = Path.Combine(Path.GetTempPath(), $"palma-ui-wave34-recovery-{Guid.NewGuid():N}");
        var stateDir = Path.Combine(tempRoot, "state");
        var vaultRoot = Path.Combine(tempRoot, "vault");
        var outDir = ResolveArtifactsParityDir();

        try
        {
            Directory.CreateDirectory(stateDir);
            Directory.CreateDirectory(vaultRoot);
            File.WriteAllText(Path.Combine(vaultRoot, "existing-family.db"), "simulated-corrupt-store");

            // Complete onboarding once, then simulate unreadable local startup storage on next boot
            var seed = PalmaOnboardingBackupCoordinator.CreateForDirectory(stateDir, vaultRoot);
            seed.CompleteOnboarding(InnvtBackupProvider.LocalOnly, null, InnvtBackupCadence.Daily, "0.1.0");

            var storageHealthy = false;
            var failingCoordinator = PalmaOnboardingBackupCoordinator.CreateForDirectory(
                stateDir,
                vaultRoot,
                storageHealthProbe: () => storageHealthy);

            var vm = new PalmaShellViewModel(failingCoordinator, evaluateStartupGate: true);
            Assert.Equal(InnvtStartupStage.StartupRecovery, vm.ActiveStartupStage);
            Assert.True(vm.IsStartupRecoveryVisible);
            Assert.False(vm.IsWorkspaceVisible);
            Assert.False(vm.IsFirstRunOnboardingVisible);
            Assert.False(vm.IsWhatsNewVisible);

            // Calm plain-English copy: ZERO raw keychain/sqlcipher/vault jargon in visible title/summary
            var visibleCopy = $"{vm.StartupRecoveryTitle} {vm.StartupRecoverySummary}";
            Assert.DoesNotContain("keychain", visibleCopy, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("sqlcipher", visibleCopy, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("vault", visibleCopy, StringComparison.OrdinalIgnoreCase);
            Assert.False(string.IsNullOrWhiteSpace(vm.StartupRecoveryDiagnostics));

            var view = new MainShellView { DataContext = vm };
            Assert.Equal(InnvtStartupStage.StartupRecovery, view.StartupGate.ActiveStage);
            Assert.False(view.RecoveryHost.IsTechnicalDetailsExpanded);

            // Render calm single-surface Desktop Dark & Mobile Light Retina 2x PNGs
            using (var desktopRecoveryBmp = HeadlessAvaloniaHarness.RenderRetina2xToPng(
                view, 1280, 800, ThemeVariant.Dark, Path.Combine(outDir, "10-wave34-startup-recovery-dark-2x.png")))
            {
                Assert.Equal(2560, desktopRecoveryBmp.Width);
                AssertNonBlankVisual(desktopRecoveryBmp, "Wave 34 Desktop Dark Calm Startup Recovery");
            }

            using (var mobileRecoveryBmp = HeadlessAvaloniaHarness.RenderRetina2xToPng(
                view, 393, 852, ThemeVariant.Light, Path.Combine(outDir, "11-wave34-startup-recovery-mobile-light-2x.png")))
            {
                Assert.Equal(786, mobileRecoveryBmp.Width);
                AssertNonBlankVisual(mobileRecoveryBmp, "Wave 34 Mobile Light Calm Startup Recovery");
            }

            // Retry while unhealthy remains on single calm recovery surface with calm status message
            vm.RetryStartupRecoveryCommand.Execute(null);
            Assert.Equal(InnvtStartupStage.StartupRecovery, vm.ActiveStartupStage);
            Assert.False(string.IsNullOrWhiteSpace(vm.StartupRecoveryStatusMessage));

            // Non-blocking Quit callback fires cleanly
            var quitCallbackCount = 0;
            vm.QuitRequestedCallback = () => quitCallbackCount++;
            vm.QuitApplicationCommand.Execute(null);
            Assert.True(vm.QuitWasRequested);
            Assert.Equal(1, quitCallbackCount);

            // Wave 36 Zero-Garbage check: ZERO Archive & Start Fresh buttons or recovery-archives folders!
            var recoveryButtons = view.RecoveryHost.GetLogicalDescendants().OfType<Button>().ToArray();
            Assert.DoesNotContain(recoveryButtons, b => string.Equals(b.Name, "PART_ArchiveButton", StringComparison.Ordinal));
            Assert.DoesNotContain(recoveryButtons, b => string.Equals(b.Content?.ToString(), "Archive & Start Fresh", StringComparison.OrdinalIgnoreCase));
            Assert.False(Directory.Exists(Path.Combine(vaultRoot, "recovery-archives")));

            // When storage becomes readable again, Retry routes cleanly back into Workspace with zero data loss!
            storageHealthy = true;
            vm.RetryStartupRecoveryCommand.Execute(null);
            Assert.Equal(InnvtStartupStage.Workspace, vm.ActiveStartupStage);
            Assert.True(vm.IsWorkspaceVisible);
            Assert.False(vm.IsStartupRecoveryVisible);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void Wave35_And_Wave36_ZeroGarbage_Calm_Recovery_RestoreFromBackup_And_DowngradeProtection_Render_And_Work()
    {
        HeadlessAvaloniaHarness.EnsureInitialized();

        var tempRoot = Path.Combine(Path.GetTempPath(), $"palma-ui-wave35-recovery-{Guid.NewGuid():N}");
        var stateDir = Path.Combine(tempRoot, "state");
        var vaultRoot = Path.Combine(tempRoot, "vault");
        var outDir = ResolveArtifactsParityDir();

        try
        {
            Directory.CreateDirectory(stateDir);
            Directory.CreateDirectory(vaultRoot);

            // Seed completed onboarding + a real encrypted CNSA 2.0 INNVTKE1 backup in LocalOnly destination
            var seeder = PalmaOnboardingBackupCoordinator.CreateForDirectory(stateDir, vaultRoot);
            seeder.CompleteOnboarding(InnvtBackupProvider.LocalOnly, null, InnvtBackupCadence.Daily, "0.1.0");
            var backupResult = seeder.WriteSelfSignedPqcBackupSnapshot(PalmaSampleFamily.CreateDefaultGraph());
            Assert.True(File.Exists(backupResult.ArchiveFilePath));

            // 1. Storage unreadable while backup exists -> BackupAvailable + Restore from Backup PRIMARY + ZERO Archive button!
            var storageHealthy = false;
            var coordinator = PalmaOnboardingBackupCoordinator.CreateForDirectory(
                stateDir,
                vaultRoot,
                storageHealthProbe: () => storageHealthy);

            var vm = new PalmaShellViewModel(coordinator, evaluateStartupGate: true);
            Assert.Equal(InnvtStartupStage.StartupRecovery, vm.ActiveStartupStage);
            Assert.Equal(InnvtStartupRecoveryReason.BackupAvailable, vm.StartupRecoveryReason);
            Assert.True(vm.CanRestoreFromBackup);
            Assert.False(string.IsNullOrWhiteSpace(vm.StartupRecoveryBackupPreview));
            Assert.True(vm.CanRetryStartupRecovery);

            var view = new MainShellView { DataContext = vm };
            Assert.True(view.RecoveryHost.CanRestoreFromBackup);
            Assert.Equal(vm.StartupRecoveryBackupPreview, view.RecoveryHost.BackupSummaryPreview);

            // Verify Wave 36 zero-garbage calm hierarchy: Restore = primary, Retry = secondary, Quit = enabled, ZERO Archive button!
            var buttons = view.RecoveryHost.GetLogicalDescendants()
                .OfType<Button>()
                .Where(b => !string.IsNullOrEmpty(b.Name))
                .ToDictionary(b => b.Name!);
            Assert.Contains("primary", buttons["PART_RestoreBackupButton"].Classes);
            Assert.Contains("secondary", buttons["PART_RetryButton"].Classes);
            Assert.False(buttons.ContainsKey("PART_ArchiveButton"));
            Assert.False(buttons.ContainsKey("PART_ConfirmArchiveButton"));
            Assert.True(buttons["PART_QuitButton"].IsEnabled);

            using (var restoreDesktopBmp = HeadlessAvaloniaHarness.RenderRetina2xToPng(
                view, 1280, 800, ThemeVariant.Dark, Path.Combine(outDir, "12-wave35-recovery-restore-backup-dark-2x.png")))
            {
                Assert.Equal(2560, restoreDesktopBmp.Width);
                AssertNonBlankVisual(restoreDesktopBmp, "Wave 36 Desktop Dark Restore From Backup Recovery");
            }

            using (var restoreMobileBmp = HeadlessAvaloniaHarness.RenderRetina2xToPng(
                view, 393, 852, ThemeVariant.Light, Path.Combine(outDir, "13-wave35-recovery-restore-backup-mobile-light-2x.png")))
            {
                Assert.Equal(786, restoreMobileBmp.Width);
                AssertNonBlankVisual(restoreMobileBmp, "Wave 36 Mobile Light Restore From Backup Recovery");
            }

            // Execute RestoreFromBackup -> verifies SHA-512 + INNVTKE1 backup and returns cleanly to Workspace!
            storageHealthy = true;
            vm.RestoreFromBackupCommand.Execute(null);
            Assert.Equal(InnvtStartupStage.Workspace, vm.ActiveStartupStage);
            Assert.True(vm.IsWorkspaceVisible);
            Assert.False(vm.IsStartupRecoveryVisible);
            Assert.True(File.Exists(Path.Combine(vaultRoot, "restored-from-backup.json")));

            // 2. Downgrade Protection -> DowngradeRequired hides Retry & Restore while keeping Quit responsive!
            var downgradeReport = new InnvtDatabaseMigrationReport(
                InnvtMigrationOutcome.DowngradeDetected,
                InitialSchemaVersion: 9,
                FinalSchemaVersion: 9,
                AppliedVersions: [],
                PreMigrationSnapshotPath: null,
                PreMigrationSnapshotSha384: null,
                IntegrityCheckPassed: true,
                RestoredFromSnapshot: false,
                DiagnosticMessage: "Database schema v9 is newer than max supported v2 in com.palma.app.");
            vm.EnterStartupRecoveryForMigrationReport(downgradeReport);

            Assert.Equal(InnvtStartupStage.StartupRecovery, vm.ActiveStartupStage);
            Assert.Equal(InnvtStartupRecoveryReason.DowngradeRequired, vm.StartupRecoveryReason);
            Assert.False(vm.CanRetryStartupRecovery);
            Assert.False(vm.CanRestoreFromBackup);
            Assert.False(buttons["PART_RetryButton"].IsVisible);
            Assert.False(buttons["PART_RestoreBackupButton"].IsVisible);
            Assert.True(buttons["PART_QuitButton"].IsVisible);
            Assert.True(buttons["PART_QuitButton"].IsEnabled);

            var downgradeVisibleCopy = $"{vm.StartupRecoveryTitle} {vm.StartupRecoverySummary}";
            Assert.DoesNotContain("keychain", downgradeVisibleCopy, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("sqlcipher", downgradeVisibleCopy, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("vault", downgradeVisibleCopy, StringComparison.OrdinalIgnoreCase);

            using (var downgradeBmp = HeadlessAvaloniaHarness.RenderRetina2xToPng(
                view, 1280, 800, ThemeVariant.Dark, Path.Combine(outDir, "14-wave35-recovery-downgrade-dark-2x.png")))
            {
                Assert.Equal(2560, downgradeBmp.Width);
                AssertNonBlankVisual(downgradeBmp, "Wave 35 Desktop Dark Downgrade Protection Recovery");
            }
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void Wave37_Draggable_Overlay_Chrome_Calm_Terms_Highlights_And_Full_Legal_Sheet_Render_And_Work()
    {
        HeadlessAvaloniaHarness.EnsureInitialized();

        var tempRoot = Path.Combine(Path.GetTempPath(), $"palma-ui-wave37-terms-{Guid.NewGuid():N}");
        var stateDir = Path.Combine(tempRoot, "state");
        var vaultRoot = Path.Combine(tempRoot, "vault");
        var outDir = ResolveArtifactsParityDir();

        try
        {
            var coordinator = PalmaOnboardingBackupCoordinator.CreateForDirectory(stateDir, vaultRoot);
            var vm = new PalmaShellViewModel(coordinator, evaluateStartupGate: true);
            Assert.Equal(InnvtStartupStage.FirstTimeOnboarding, vm.ActiveStartupStage);
            Assert.Equal(4, vm.OnboardingTermsHighlights.Count);
            Assert.Equal("https://palma.innvt.in/legal/terms", vm.OnboardingFullTermsUrl);
            Assert.DoesNotContain("Pre-Release Template", vm.OnboardingFullAgreementText, StringComparison.OrdinalIgnoreCase);

            var view = new MainShellView { DataContext = vm };

            // 1. Verify 44px PART_WindowDragStrip exists inside Onboarding, Recovery, and What's New overlays
            foreach (var host in new Control[] { view.OnboardingHost, view.RecoveryHost, view.WhatsNewOverlay })
            {
                var dragStrip = host.GetLogicalDescendants()
                    .OfType<Border>()
                    .FirstOrDefault(b => string.Equals(b.Name, "PART_WindowDragStrip", StringComparison.Ordinal));
                Assert.NotNull(dragStrip);
                Assert.Equal(44d, dragStrip!.Height);
            }

            // 2. Expand Google-style Calm Terms card and verify 4 structured highlight rows + Read Full Terms trigger
            var agreementCard = view.OnboardingHost.GetLogicalDescendants()
                .OfType<InnvtExpandableAgreementCard>()
                .FirstOrDefault();
            Assert.NotNull(agreementCard);
            Assert.False(agreementCard!.IsExpanded);
            agreementCard.IsExpanded = true;

            var highlightRows = agreementCard.GetLogicalDescendants()
                .OfType<Grid>()
                .Where(g => g.Name is not null && g.Name.StartsWith("PART_TermsHighlight_", StringComparison.Ordinal))
                .ToArray();
            Assert.Equal(4, highlightRows.Length);

            var readFullTermsBtn = agreementCard.GetLogicalDescendants()
                .OfType<Button>()
                .FirstOrDefault(b => string.Equals(b.Name, "PART_ReadFullTermsButton", StringComparison.Ordinal));
            Assert.NotNull(readFullTermsBtn);

            using (var expandedBmp = HeadlessAvaloniaHarness.RenderRetina2xToPng(
                view, 1280, 800, ThemeVariant.Dark, Path.Combine(outDir, "15-wave37-onboarding-calm-terms-expanded-dark-2x.png")))
            {
                Assert.Equal(2560, expandedBmp.Width);
                AssertNonBlankVisual(expandedBmp, "Wave 37 Desktop Dark Onboarding Calm Terms Expanded");
            }

            // 3. Open frosted scrollable full legal document modal (PART_FullTermsSheet)
            view.OnboardingHost.IsFullTermsOpen = true;
            var fullSheet = view.OnboardingHost.GetLogicalDescendants()
                .OfType<GlassSurface>()
                .FirstOrDefault(s => string.Equals(s.Name, "PART_FullTermsSheet", StringComparison.Ordinal));
            Assert.NotNull(fullSheet);

            var openUrlBtn = view.OnboardingHost.GetLogicalDescendants()
                .OfType<Button>()
                .FirstOrDefault(b => string.Equals(b.Name, "PART_OpenFullTermsUrlButton", StringComparison.Ordinal));
            Assert.NotNull(openUrlBtn);
            Assert.True(openUrlBtn!.IsVisible);

            using (var fullSheetBmp = HeadlessAvaloniaHarness.RenderRetina2xToPng(
                view, 1280, 800, ThemeVariant.Dark, Path.Combine(outDir, "16-wave37-onboarding-full-terms-sheet-dark-2x.png")))
            {
                Assert.Equal(2560, fullSheetBmp.Width);
                AssertNonBlankVisual(fullSheetBmp, "Wave 37 Desktop Dark Full Legal Terms Sheet");
            }

            view.OnboardingHost.IsFullTermsOpen = false;
            Assert.False(view.OnboardingHost.IsFullTermsOpen);

            // 4. Settings Terms overlay full legal document toggle works cleanly
            vm.OpenTermsDialogCommand.Execute(null);
            Assert.True(vm.IsTermsDialogOpen);
            Assert.False(vm.IsSettingsFullTermsDocumentVisible);
            vm.ToggleSettingsFullTermsDocumentCommand.Execute(null);
            Assert.True(vm.IsSettingsFullTermsDocumentVisible);
            vm.CloseTermsDialogCommand.Execute(null);
            Assert.False(vm.IsTermsDialogOpen);
            Assert.False(vm.IsSettingsFullTermsDocumentVisible);

            // 5. Wave 37.1 Regression Guard: post-Show() live IsReducedMotion toggle (true -> false -> true)
            //    must NEVER throw ControlTheme hot-swap InvalidOperationException on a mounted Window!
            var liveWindow = new Window
            {
                Width = 1280,
                Height = 800,
                RequestedThemeVariant = ThemeVariant.Dark,
                Content = view,
            };
            try
            {
                liveWindow.Show();
                liveWindow.Measure(new Size(1280, 800));
                liveWindow.Arrange(new Rect(0, 0, 1280, 800));
                Dispatcher.UIThread.RunJobs();

                view.OnboardingHost.IsReducedMotion = true;
                Dispatcher.UIThread.RunJobs();
                Assert.True(agreementCard.IsReducedMotion);

                view.OnboardingHost.IsReducedMotion = false;
                Dispatcher.UIThread.RunJobs();
                Assert.False(agreementCard.IsReducedMotion);

                view.OnboardingHost.IsReducedMotion = true;
                Dispatcher.UIThread.RunJobs();
                Assert.True(agreementCard.IsReducedMotion);

                agreementCard.IsExpanded = false;
                Dispatcher.UIThread.RunJobs();
                agreementCard.IsExpanded = true;
                Dispatcher.UIThread.RunJobs();
                Assert.True(agreementCard.IsExpanded);
            }
            finally
            {
                liveWindow.Content = null;
                liveWindow.Close();
                Dispatcher.UIThread.RunJobs();
            }
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void Wave38_And_Wave38_1_SplitBackFooter_SettingsBackupMigration_ConflictSheet_And_TilingSafeWindow()
    {
        HeadlessAvaloniaHarness.EnsureInitialized();

        var outDir = ResolveArtifactsParityDir();
        var tempRoot = Path.Combine(Path.GetTempPath(), $"palma-wave38-ui-{Guid.NewGuid():N}");
        var stateDir = Path.Combine(tempRoot, "state");
        var localBackupRoot = Path.Combine(tempRoot, "local-backups");
        var liveVaultDir = Path.Combine(tempRoot, "vault");

        try
        {
            var coordinator = PalmaOnboardingBackupCoordinator.CreateForDirectory(
                stateDir,
                localBackupRoot,
                liveVaultDirectory: liveVaultDir);
            var vm = new PalmaShellViewModel(coordinator, evaluateStartupGate: true);
            var view = new MainShellView { DataContext = vm };

            // 1. Wave 38 Pillar A: Onboarding Step 2 (Backup) & Step 3 (Quick Start) inherit balanced
            //    96x40 chevron-left Back split footer with zero cramped overrides!
            Assert.Equal(InnvtStartupStage.FirstTimeOnboarding, vm.ActiveStartupStage);
            view.OnboardingHost.CurrentStep = InnvtOnboardingStep.Backup;

            var backupBackBtn = view.OnboardingHost.GetLogicalDescendants()
                .OfType<Button>()
                .FirstOrDefault(b => string.Equals(b.Name, "PART_BackupBackButton", StringComparison.Ordinal));
            Assert.NotNull(backupBackBtn);
            Assert.True(backupBackBtn!.MinWidth >= 96d, $"Expected PART_BackupBackButton MinWidth >= 96, got {backupBackBtn.MinWidth}");
            Assert.True(backupBackBtn.MinHeight >= 40d, $"Expected PART_BackupBackButton MinHeight >= 40, got {backupBackBtn.MinHeight}");
            var backupBackIcon = backupBackBtn.GetLogicalDescendants()
                .OfType<IconView>()
                .FirstOrDefault(i => string.Equals(i.IconId, "chevron-left", StringComparison.Ordinal));
            Assert.NotNull(backupBackIcon);

            using (var step2Bmp = HeadlessAvaloniaHarness.RenderRetina2xToPng(
                view, 1280, 800, ThemeVariant.Dark, Path.Combine(outDir, "17-wave38-onboarding-backup-split-footer-dark-2x.png")))
            {
                Assert.Equal(2560, step2Bmp.Width);
                AssertNonBlankVisual(step2Bmp, "Wave 38 Onboarding Step 2 Balanced Back Split Footer Dark");
            }

            view.OnboardingHost.CurrentStep = InnvtOnboardingStep.ProductQuickStart;
            var quickStartBackBtn = view.OnboardingHost.GetLogicalDescendants()
                .OfType<Button>()
                .FirstOrDefault(b => string.Equals(b.Name, "PART_QuickStartBackButton", StringComparison.Ordinal));
            Assert.NotNull(quickStartBackBtn);
            Assert.True(quickStartBackBtn!.MinWidth >= 96d);
            Assert.True(quickStartBackBtn.MinHeight >= 40d);
            Assert.NotNull(quickStartBackBtn.GetLogicalDescendants()
                .OfType<IconView>()
                .FirstOrDefault(i => string.Equals(i.IconId, "chevron-left", StringComparison.Ordinal)));

            // 2. Wave 38 Pillar B: Live Settings InnvtBackupDestinationSettingsView + destination picker + 3-way conflict sheet
            vm.CompleteFirstRunOnboardingCommand.Execute(new InnvtOnboardingCompletionArgs(
                InnvtBackupProvider.LocalOnly, null, InnvtBackupCadence.Daily, TermsAccepted: true));
            Assert.Equal(InnvtStartupStage.Workspace, vm.ActiveStartupStage);

            vm.OpenBackupSettingsCommand.Execute(null);
            Assert.True(vm.IsBackupSettingsSheetOpen);
            vm.IsBackupDestinationPickerOpen = true;
            vm.PendingBackupProvider = InnvtBackupProvider.CustomFolder;
            vm.BackupCustomPath = Path.Combine(tempRoot, "family-ssd-archive");

            var settingsView = view.BackupDestinationSettingsView;
            var settingsButtons = settingsView.GetLogicalDescendants()
                .OfType<Button>()
                .Where(b => !string.IsNullOrEmpty(b.Name))
                .ToDictionary(b => b.Name!, b => b, StringComparer.Ordinal);
            Assert.True(settingsButtons.ContainsKey("PART_BackupNowButton"));
            Assert.True(settingsButtons.ContainsKey("PART_ChangeDestinationButton"));
            Assert.True(settingsButtons.ContainsKey("PART_SettingsTile_LocalOnly"));
            Assert.True(settingsButtons.ContainsKey("PART_SettingsTile_AppleICloudDrive"));
            Assert.True(settingsButtons.ContainsKey("PART_SettingsTile_GoogleDrive"));
            Assert.True(settingsButtons.ContainsKey("PART_SettingsTile_OneDrive"));
            Assert.True(settingsButtons.ContainsKey("PART_SettingsTile_CustomFolder"));
            Assert.True(settingsButtons.ContainsKey("PART_ApplyDestinationButton"));
            Assert.True(settingsButtons.ContainsKey("PART_PickerCancelButton"));

            using (var settingsBmp = HeadlessAvaloniaHarness.RenderRetina2xToPng(
                view, 1280, 800, ThemeVariant.Dark, Path.Combine(outDir, "18-wave38-settings-backup-migration-dark-2x.png")))
            {
                Assert.Equal(2560, settingsBmp.Width);
                AssertNonBlankVisual(settingsBmp, "Wave 38 Settings Backup Destination Picker Dark");
            }

            // Exercise embedded InnvtBackupMigrationSheet 3-way conflict resolution overlay
            var conflictManifest = new InnvtBackupArchiveManifest
            {
                AppId = "com.palma.app",
                AppVersion = "0.1.0",
                DatabaseSchemaVersion = PalmaVaultStore.CurrentSchemaVersion,
                KeyFingerprintSha256 = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
                CreatedUtc = DateTimeOffset.UtcNow.AddHours(-2),
                Provider = InnvtBackupProvider.AppleICloudDrive,
                Cadence = InnvtBackupCadence.Daily,
                Files = [new InnvtBackupFileDigest("palma-family.db", 262_144, "abcdef0123456789")],
            };
            settingsView.MigrationSheet.ConflictInfo = new InnvtBackupConflictInfo(
                TargetDirectoryPath: Path.Combine(tempRoot, "icloud-palma-backups"),
                HasManifest: true,
                Manifest: conflictManifest,
                IsVerifiedIntact: true,
                KeyFingerprintMatches: true,
                TotalSizeBytes: 262_144,
                ArtifactCount: 2,
                SummaryDescription: "Encrypted backup v0.1.0 saved 2 hours ago (256 KB, verified)");
            settingsView.MigrationSheet.Mode = InnvtBackupMigrationSheetMode.ConflictResolution;
            settingsView.MigrationSheet.IsOpen = true;

            var conflictButtons = settingsView.MigrationSheet.GetLogicalDescendants()
                .OfType<Button>()
                .Where(b => !string.IsNullOrEmpty(b.Name))
                .ToDictionary(b => b.Name!, b => b, StringComparer.Ordinal);
            Assert.True(conflictButtons.ContainsKey("PART_ConflictOverwriteButton"));
            Assert.True(conflictButtons.ContainsKey("PART_ConflictRestoreButton"));
            Assert.True(conflictButtons.ContainsKey("PART_ConflictCancelButton"));

            using (var conflictBmp = HeadlessAvaloniaHarness.RenderRetina2xToPng(
                view, 1280, 800, ThemeVariant.Dark, Path.Combine(outDir, "19-wave38-settings-backup-conflict-sheet-dark-2x.png")))
            {
                Assert.Equal(2560, conflictBmp.Width);
                AssertNonBlankVisual(conflictBmp, "Wave 38 Settings Backup Conflict Resolution Sheet Dark");
            }

            settingsView.MigrationSheet.IsOpen = false;
            vm.CloseActiveOverlayCommand.Execute(null);

            // 3. Wave 38.1: Tiling-safe MainWindow defaults (MinWidth <= 480, MinHeight <= 480) & public InnvtOverlayDragHelper
            Assert.Equal("PART_WindowDragStrip", view.BackupSettingsDragStripControl.Name);
            Assert.Equal("PART_WindowDragStrip", view.TermsOverlayDragStripControl.Name);

            var mainWindow = new MainWindow(vm);
            try
            {
                Assert.True(mainWindow.CanResize);
                Assert.True(mainWindow.MinWidth <= InnvtWindowChrome.DefaultTilingSafeMinWidth,
                    $"Expected tiling-safe MinWidth <= {InnvtWindowChrome.DefaultTilingSafeMinWidth}, got {mainWindow.MinWidth}");
                Assert.True(mainWindow.MinHeight <= InnvtWindowChrome.DefaultTilingSafeMinHeight,
                    $"Expected tiling-safe MinHeight <= {InnvtWindowChrome.DefaultTilingSafeMinHeight}, got {mainWindow.MinHeight}");
                Assert.Equal(1280d, mainWindow.Width);
                Assert.Equal(800d, mainWindow.Height);
            }
            finally
            {
                mainWindow.Close();
                Dispatcher.UIThread.RunJobs();
            }
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }
}
