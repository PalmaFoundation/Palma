// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Innvt.Framework.Abstractions.Lifecycle;
using Innvt.Framework.AI.Abstractions;
using Innvt.Framework.Avalonia.Desktop;
using Innvt.Framework.Avalonia.Presentation;
using Innvt.Framework.Core.Lifecycle;
using Microsoft.Data.Sqlite;
using Palma.Core.Domain;
using Palma.Core.Services;
using Palma.Infrastructure.AI;
using Palma.Infrastructure.Storage;
using Palma.UI;
using Palma.UI.ViewModels;

namespace Palma.Desktop;

internal static class Program
{
    private static readonly InnvtDesktopBootstrapOptions BootstrapOptions = new(
        UseInterFont: true,
        ShowInDockOnMacOs: true,
        EnableTraceLogging: true);

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 0 && string.Equals(args[0], "--cold-launch-smoke", StringComparison.Ordinal))
        {
            return RunColdLaunchSmoke();
        }

        var drainCoordinator = new DesktopShutdownDrainCoordinator();
        return InnvtDesktopBootstrap.StartDesktopLifetime<PalmaDesktopApp>(
            PalmaApp.CanonicalIdentity,
            args,
            onLifetimeCreated: static (lifetime, lifecycle) =>
            {
                if (Application.Current is PalmaDesktopApp app)
                {
                    app.BindLifecycleCoordinator(lifecycle);
                }

                if (lifetime.MainWindow is { } mainWindow)
                {
                    lifecycle.AttachWindow(mainWindow);
                }
            },
            drainCoordinator: drainCoordinator,
            options: BootstrapOptions);
    }

    private static int RunColdLaunchSmoke()
    {
        PalmaSqlCipherRuntime.EnsureInitialized();
        var tempProfile = Path.Combine(Path.GetTempPath(), $"palma-smoke-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempProfile);
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var ct = cts.Token;

            // 1. Real AES-256 SQLCipher 4.19.0 encrypted vault round-trip & wrong-passphrase guard
            var dbPath = Path.Combine(tempProfile, "smoke-vault.db");
            var graph = PalmaSampleFamily.CreateDefaultGraph();
            var vault = new PalmaVaultStore(dbPath, "palma-smoke-key-2026");
            vault.InitializeAsync(ct).GetAwaiter().GetResult();
            vault.UpsertMemberAsync(graph.Members[0], ct).GetAwaiter().GetResult();
            var wrongKeyRejected = false;
            try
            {
                var wrongVault = new PalmaVaultStore(dbPath, "wrong-smoke-key");
                wrongVault.InitializeAsync(ct).GetAwaiter().GetResult();
            }
            catch (SqliteException)
            {
                wrongKeyRejected = true;
            }

            // 2. Live libava_mobile_ffi + live native Rust ava_memkernel_* + Wave 4C Stage 2 catalog
            var orchestrator = PalmaAvaOrchestrator.OpenAsync(
                profileRootDirectory: tempProfile,
                allowStagedNativeOpen: true,
                stagedBaseDirectory: AppContext.BaseDirectory,
                ct: ct).GetAwaiter().GetResult();
            try
            {
                var status = orchestrator.GetRuntimeStatusAsync(ct).GetAwaiter().GetResult();
                var avail = orchestrator.GetAvailabilityAsync(ct).GetAwaiter().GetResult();

                // Verify live native Rust MemKernel U > T > A violation refusal
                var vitalUpsert = orchestrator.MemKernel.RecordVerifiedVitalFactAsync(
                    "vital.devaki.birth", "1938-05-14 Thrissur Municipal Archive", "sha256:8c4a91d2", ct)
                    .GetAwaiter().GetResult();
                var oralOverwriteAttempt = orchestrator.MemKernel.RecordOralStoryMemoryAsync(
                    "vital.devaki.birth", "Oral anecdote 1936", "oral-smoke", ct)
                    .GetAwaiter().GetResult();

                // 3. BFS Kinship resolver + GEDCOM 7.0 living-minor scrub + 23 languages
                var kinship = new KinshipPathResolver().ResolvePath(
                    graph, PalmaSampleFamily.MeeraId, PalmaSampleFamily.RaghavanId, "ml-IN");
                var gedcom = Gedcom7Serializer.ExportGedcom7(graph, VisibilityCircle.ExtendedFamily, scrubLivingRelatives: true);
                var minorsScrubbed =
                    !gedcom.Contains("Aarav", StringComparison.Ordinal) &&
                    !gedcom.Contains("Ananya", StringComparison.Ordinal) &&
                    gedcom.Contains(FamilyPrivacyGuard.RedactedMinorDisplayName, StringComparison.Ordinal);

                var vm = new PalmaShellViewModel();
                var appProbe = new PalmaDesktopApp();
                InnvtApplicationConfigurator.VerifyConfigured(appProbe);
                var hasConfiguredName = InnvtApplicationConfigurator.TryGetConfiguredDisplayName(appProbe, out var configuredName);

                // 4. Framework Wave 31 bounded < 200 ms non-blocking shutdown drain verification
                var drain = new DesktopShutdownDrainCoordinator();
                using var drainReg = drain.RegisterParticipant("palma.smoke.memkernel", _ => vm.DisposeAsync());
                var shutdownReport = drain.BeginShutdownAsync().GetAwaiter().GetResult();
                var shutdownFast =
                    shutdownReport.Phase == InnvtShutdownPhase.Completed &&
                    shutdownReport.Elapsed < TimeSpan.FromMilliseconds(200);

                var ok =
                    wrongKeyRejected &&
                    status.IsNativeAvaReady &&
                    status.IsMemKernelNativeActive &&
                    status.IsOfflineOnlyDefault &&
                    vitalUpsert.Accepted &&
                    !oralOverwriteAttempt.Accepted &&
                    oralOverwriteAttempt.EffectiveTrustRing == MemKernelTrustRing.Tool &&
                    avail.Stage2ModelsCount == 6 &&
                    avail.TotalCatalogModels >= 6 &&
                    string.Equals(kinship.RomanizedTitle, "Valyachan", StringComparison.Ordinal) &&
                    minorsScrubbed &&
                    vm.AvailableLanguages.Count == 23 &&
                    hasConfiguredName &&
                    string.Equals(configuredName, "Palma", StringComparison.Ordinal) &&
                    shutdownFast;

                if (!ok)
                {
                    Console.Error.WriteLine(
                        $"COLD_LAUNCH_SMOKE_FAILED: appName={configuredName} shutdownPhase={shutdownReport.Phase} shutdownDrainMs={shutdownReport.Elapsed.TotalMilliseconds:F1} " +
                        $"sqlcipher={PalmaSqlCipherRuntime.LoadedSqliteVersion} wrongKeyRejected={wrongKeyRejected} " +
                        $"nativeAva={status.IsNativeAvaReady} memKernelNative={status.IsMemKernelNativeActive} refusal={oralOverwriteAttempt.RefusalCode} " +
                        $"stage2={avail.Stage2ModelsCount} total={avail.TotalCatalogModels} kinship={kinship.RomanizedTitle} " +
                        $"minorsScrubbed={minorsScrubbed} languages={vm.AvailableLanguages.Count} offlineOnly={status.IsOfflineOnlyDefault}");
                    return 1;
                }

                Console.WriteLine(
                    $"COLD_LAUNCH_SMOKE_OK: appName={configuredName} shutdownDrainMs={shutdownReport.Elapsed.TotalMilliseconds:F1} " +
                    $"sqlcipher={PalmaSqlCipherRuntime.LoadedSqliteVersion} wrongKeyRejected={wrongKeyRejected} " +
                    $"nativeAva={status.IsNativeAvaReady} memKernelNative={status.IsMemKernelNativeActive} refusal={oralOverwriteAttempt.RefusalCode} " +
                    $"stage2={avail.Stage2ModelsCount} liveCatalog={avail.TotalCatalogModels} kinship={kinship.RomanizedTitle} " +
                    $"minorsScrubbed={minorsScrubbed} languages={vm.AvailableLanguages.Count} offlineOnly={status.IsOfflineOnlyDefault}");
                return 0;
            }
            finally
            {
                orchestrator.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        }
        finally
        {
            if (Directory.Exists(tempProfile))
                Directory.Delete(tempProfile, recursive: true);
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        InnvtDesktopBootstrap.Build<PalmaDesktopApp>(
            PalmaApp.CanonicalIdentity,
            options: BootstrapOptions);
}

public sealed class PalmaDesktopApp : Application
{
    private InnvtDesktopLifecycleCoordinator? _lifecycleCoordinator;
    private MainWindow? _mainWindow;
    private PalmaShellViewModel? _shellViewModel;
    private IDisposable? _shutdownRegistration;

    public PalmaDesktopApp()
    {
        InnvtApplicationConfigurator.Configure(this, PalmaApp.CanonicalIdentity);
    }

    public void BindLifecycleCoordinator(InnvtDesktopLifecycleCoordinator lifecycleCoordinator)
    {
        ArgumentNullException.ThrowIfNull(lifecycleCoordinator);
        _lifecycleCoordinator = lifecycleCoordinator;

        if (_mainWindow is not null)
        {
            lifecycleCoordinator.AttachWindow(_mainWindow);
        }

        RegisterShellShutdownParticipant();
    }

    public override void Initialize()
    {
        InnvtApplicationConfigurator.Configure(this, PalmaApp.CanonicalIdentity);
        RequestedThemeVariant = ThemeVariant.Dark;
        PalmaApp.ApplySharedTheme(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _shellViewModel = PalmaShellViewModel.CreateForLiveSession();
            _shellViewModel.QuitRequestedCallback = () => desktop.TryShutdown(0);
            _mainWindow = new MainWindow(_shellViewModel);
            desktop.MainWindow = _mainWindow;
            _lifecycleCoordinator?.AttachWindow(_mainWindow);
            RegisterShellShutdownParticipant();
        }
        base.OnFrameworkInitializationCompleted();
    }

    private void RegisterShellShutdownParticipant()
    {
        if (_shutdownRegistration is not null || _lifecycleCoordinator is null || _shellViewModel is null)
        {
            return;
        }

        var vm = _shellViewModel;
        _shutdownRegistration = _lifecycleCoordinator.DrainCoordinator.RegisterParticipant(
            "palma.shell.memkernel",
            _ => vm.DisposeAsync());
    }
}
