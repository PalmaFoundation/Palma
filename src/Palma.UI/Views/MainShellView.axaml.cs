// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Innvt.Framework.Avalonia.Controls;
using Innvt.Framework.Avalonia.Controls.Onboarding;
using Innvt.Framework.Avalonia.Presentation;
using Palma.Infrastructure.Storage;
using Palma.UI.Controls;
using Palma.UI.ViewModels;

namespace Palma.UI.Views;

public partial class MainShellView : UserControl
{
    private bool _brandMarkMounted;
    private PalmaShellViewModel? _observedViewModel;

    public MainShellView()
    {
        InitializeComponent();
        AttachPalmaBrandMark();

        var drawerAvaMark = InnvtBrandMarks.CreateAvaSereneHoverMonochromeMark(15d);
        drawerAvaMark.Name = "PART_AskAvaDrawerMark";
        drawerAvaMark.Bind(Shape.FillProperty, AskAvaDrawerTitle.GetObservable(TextBlock.ForegroundProperty));
        AskAvaDrawerMarkHost.Content = drawerAvaMark;

        // Reuse Figma master 3:2 PalmaLogoSlot inside Framework Wave 33/34 Recovery, Onboarding & What's New controls
        StartupRecoveryHost.LogoContent = new PalmaLogoSlot
        {
            Name = "PART_RecoveryPalmaLogo",
            SlotSize = 28d,
            ShowBadgeContainer = true,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        OnboardingFlowHost.LogoContent = new PalmaLogoSlot
        {
            Name = "PART_OnboardingPalmaLogo",
            SlotSize = 56d,
            ShowBadgeContainer = true,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        WhatsNewDialog.LogoContent = new PalmaLogoSlot
        {
            Name = "PART_WhatsNewPalmaLogo",
            SlotSize = 44d,
            ShowBadgeContainer = true,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        OnboardingFlowHost.BrowseFolderRequested += (_, _) => _ = BrowseBackupFolderAsync();
        SettingsBackupPreferenceStep.BrowseFolderRequested += (_, _) => _ = BrowseBackupFolderAsync();
        OpenLegalUrlButton.Click += (_, _) => _ = LaunchLegalUrlAsync();

        // Wave 37 Draggable Overlay Chrome for Settings re-entry overlays (44px top drag strip + empty backdrop drag)
        var leftInset = OperatingSystem.IsMacOS() ? InnvtWindowChrome.MacOsTrafficLightLeftInset : 0d;
        BackupSettingsDragStrip.Margin = new Thickness(leftInset, 0d, 0d, 0d);
        TermsOverlayDragStrip.Margin = new Thickness(leftInset, 0d, 0d, 0d);
        AttachWindowMoveDrag(BackupSettingsDragStrip, ignoreInteractiveChildren: false);
        AttachWindowMoveDrag(TermsOverlayDragStrip, ignoreInteractiveChildren: false);
        AttachWindowMoveDrag(BackupSettingsOverlay, ignoreInteractiveChildren: true);
        AttachWindowMoveDrag(BackupSettingsScroller, ignoreInteractiveChildren: true);
        AttachWindowMoveDrag(TermsAgreementOverlay, ignoreInteractiveChildren: true);
        AttachWindowMoveDrag(TermsAgreementScroller, ignoreInteractiveChildren: true);

        SpatialShell.AttachedToVisualTree += (_, _) => AttachPalmaBrandMark();
        SpatialShell.NavItemSelected += (_, args) =>
        {
            if (DataContext is PalmaShellViewModel vm)
                vm.SelectSection(args.Item.Id);
        };
        SpatialShell.CollectionItemSelected += (_, args) =>
        {
            if (DataContext is PalmaShellViewModel vm)
            {
                if (args.Item.Id == "br-onam")
                    vm.SelectSection("gatherings");
                else
                    vm.SelectSection("tree");
            }
        };
        SpatialShell.PropertyChanged += (_, args) =>
        {
            if (args.Property == InnvtSpatialShell.IsCompactLayoutProperty)
                SyncCompactLayoutState();
        };
        SpatialShell.LayoutUpdated += (_, _) =>
        {
            AttachPalmaBrandMark();
            SyncCompactLayoutState();
        };
        SpatialShell.SizeChanged += (_, _) => SyncCompactLayoutState();
        SizeChanged += (_, _) => SyncCompactLayoutState();
        DataContextChanged += (_, _) =>
        {
            RebindViewModelObserver();
            SyncCompactLayoutState();
        };

        AddHandler(KeyDownEvent, OnShellKeyDown, RoutingStrategies.Tunnel);
    }

    public InnvtSpatialShell Shell => SpatialShell;
    public InnvtStartupGateOverlayHost StartupGate => StartupGateHost;
    public InnvtStartupRecoveryHost RecoveryHost => StartupRecoveryHost;
    public InnvtOnboardingFlowHost OnboardingHost => OnboardingFlowHost;
    public InnvtWhatsNewDialog WhatsNewOverlay => WhatsNewDialog;
    public InnvtBackupPreferenceStep BackupSettingsStep => SettingsBackupPreferenceStep;
    public InnvtExpandableAgreementCard TermsCard => SettingsAgreementCard;

    private void RebindViewModelObserver()
    {
        if (_observedViewModel is not null)
        {
            _observedViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _observedViewModel = null;
        }

        if (DataContext is PalmaShellViewModel vm)
        {
            _observedViewModel = vm;
            vm.PropertyChanged += OnViewModelPropertyChanged;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not PalmaShellViewModel vm)
            return;

        if (e.PropertyName == nameof(PalmaShellViewModel.IsQuickSearchOpen) && vm.IsQuickSearchOpen)
        {
            Dispatcher.UIThread.Post(() =>
            {
                QuickSearchInput.Focus();
                QuickSearchInput.SelectAll();
            }, DispatcherPriority.Input);
        }
        else if (e.PropertyName == nameof(PalmaShellViewModel.IsAskAvaOpen) && vm.IsAskAvaOpen)
        {
            Dispatcher.UIThread.Post(() => AskAvaInput.Focus(), DispatcherPriority.Input);
        }
    }

    private void OnShellKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not PalmaShellViewModel vm)
            return;

        // Startup recovery and first-run onboarding MUST NEVER auto-dismiss or be bypassed via Escape/shortcuts.
        if (vm.IsStartupRecoveryVisible || vm.IsFirstRunOnboardingVisible)
            return;

        if (e.Key == Key.Escape && vm.IsWhatsNewVisible)
        {
            vm.DismissWhatsNewCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && (vm.IsQuickSearchOpen || vm.IsAskAvaOpen || vm.IsRedactionSheetOpen || vm.IsBackupSettingsSheetOpen || vm.IsTermsDialogOpen))
        {
            vm.CloseActiveOverlayCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter && vm.IsQuickSearchOpen && QuickSearchInput.IsFocused)
        {
            vm.ActivateQuickSearchHitCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter && vm.IsAskAvaOpen && AskAvaInput.IsFocused)
        {
            if (vm.SendAskAvaCommand.CanExecute(null))
                vm.SendAskAvaCommand.Execute(null);
            e.Handled = true;
            return;
        }

        var primaryModifier = e.KeyModifiers.HasFlag(KeyModifiers.Meta) || e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (!primaryModifier)
            return;

        switch (e.Key)
        {
            case Key.K:
                vm.ToggleQuickSearchCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.J:
                vm.ToggleAskAvaCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.OemComma:
                vm.OpenSettingsCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.D1:
                vm.SelectSection("courtyard");
                e.Handled = true;
                break;
            case Key.D2:
                vm.SelectSection("tree");
                e.Handled = true;
                break;
            case Key.D3:
                vm.SelectSection("stories");
                e.Handled = true;
                break;
            case Key.D4:
                vm.SelectSection("gatherings");
                e.Handled = true;
                break;
            case Key.D5:
                vm.SelectSection("vault");
                e.Handled = true;
                break;
        }
    }

    private void AttachPalmaBrandMark()
    {
        if (_brandMarkMounted)
            return;

        var topBar = SpatialShell.GetLogicalDescendants()
            .OfType<Border>()
            .FirstOrDefault(b => b.Name == "PART_TopBar")
            ?? SpatialShell.GetVisualDescendants()
                .OfType<Border>()
                .FirstOrDefault(b => b.Name == "PART_TopBar");

        var brandBadge = topBar?.GetLogicalDescendants()
            .OfType<Border>()
            .FirstOrDefault(b => b.Width == 24d && b.Height == 24d && b.Child is IconView)
            ?? topBar?.GetVisualDescendants()
                .OfType<Border>()
                .FirstOrDefault(b => b.Width == 24d && b.Height == 24d && b.Child is IconView);

        if (brandBadge is null)
            return;

        brandBadge.Child = new PalmaLogoSlot
        {
            Name = "PART_PalmaTopBarLogo",
            SlotSize = 20d,
            ShowBadgeContainer = false,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _brandMarkMounted = true;
    }

    private void SyncCompactLayoutState()
    {
        var compact = SpatialShell.IsCompactLayout;
        var w = Bounds.Width;
        var tabletSplit = !compact && w >= 680d && w <= 1040d;
        if (DataContext is PalmaShellViewModel vm)
        {
            if (vm.IsCompactViewport != compact)
                vm.IsCompactViewport = compact;
            if (vm.IsTabletSplitViewport != tabletSplit)
                vm.IsTabletSplitViewport = tabletSplit;
        }

        SpatialShell.Margin = compact ? new Thickness(0) : new Thickness(10);
        SpatialShell.ShellCornerRadius = compact ? new CornerRadius(0) : new CornerRadius(20);
    }

    private async Task BrowseBackupFolderAsync()
    {
        if (DataContext is not PalmaShellViewModel vm)
            return;

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider is not { CanPickFolder: true } storageProvider)
            return;

        var picked = await storageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose Encrypted Palma Backup Folder",
            AllowMultiple = false,
        });

        var localPath = picked.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(localPath))
        {
            vm.BackupCustomPath = localPath;
        }
    }

    private async Task LaunchLegalUrlAsync()
    {
        if (Uri.TryCreate(PalmaOnboardingBackupCoordinator.FullTermsUrl, UriKind.Absolute, out var uri)
            && TopLevel.GetTopLevel(this) is { } topLevel)
        {
            try
            {
                await topLevel.Launcher.LaunchUriAsync(uri);
            }
            catch
            {
                // Host OS launcher failure never throws out of legal sheet UI.
            }
        }
    }

    private static void AttachWindowMoveDrag(Control surface, bool ignoreInteractiveChildren)
    {
        surface.PointerPressed += (_, e) =>
        {
            var props = e.GetCurrentPoint(surface).Properties;
            if (!props.IsLeftButtonPressed)
                return;

            if (ignoreInteractiveChildren && IsFromInteractiveDescendant(e.Source as Visual))
                return;

            if (TopLevel.GetTopLevel(surface) is Window window)
            {
                e.Handled = true;
                window.BeginMoveDrag(e);
            }
        };
    }

    private static bool IsFromInteractiveDescendant(Visual? source)
    {
        for (var current = source; current is not null; current = current.GetVisualParent())
        {
            if (current is Button or ToggleButton or TextBox or ScrollBar or Thumb or CheckBox or RadioButton or ComboBox)
                return true;
        }
        return false;
    }
}
