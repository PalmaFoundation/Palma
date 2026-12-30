// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using Avalonia.Media;
using Avalonia.Styling;
using Innvt.Framework.Avalonia.Presentation;
using SkiaSharp;
using Palma.Desktop;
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
        Assert.Equal(4, app.Styles.Count);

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
}
