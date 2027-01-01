// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Innvt.Framework.Abstractions.Lifecycle;
using Innvt.Framework.Avalonia.Presentation;
using Palma.UI.ViewModels;
using Palma.UI.Views;

namespace Palma.UI;

public sealed class PalmaApp : Application
{
    /// <summary>
    /// Single authoritative cross-platform application identity shared across macOS, Windows,
    /// Linux, iOS, Android, and Web hosts via Innvt Framework Wave 31.
    /// </summary>
    public static readonly InnvtAppIdentity CanonicalIdentity = new(
        brandId: "palma",
        displayName: "Palma",
        applicationId: "com.palma.app",
        keychainService: "com.palma.app",
        version: new AppSemanticVersion(0, 1, 0));

    private bool _initialized;

    public override void Initialize()
    {
        if (_initialized)
            return;
        InnvtApplicationConfigurator.Configure(this, CanonicalIdentity);
        AvaloniaXamlLoader.Load(this);
        _initialized = true;
    }

    /// <summary>
    /// Attaches fresh ResourceInclude and StyleInclude instances for Innvt Framework's
    /// DesignTokens, PalmaBrandTokens (Heritage Nilavilakku Maroon &amp; Antique Teak Glassmorphism),
    /// FluentTheme, InnvtSpatialShell, and Palma Heritage Glass card styles to a host Application.
    /// </summary>
    public static void ApplySharedTheme(Application app)
    {
        ArgumentNullException.ThrowIfNull(app);
        InnvtApplicationConfigurator.Configure(app, CanonicalIdentity);
        app.RequestedThemeVariant ??= ThemeVariant.Dark;

        var baseUri = new Uri("avares://Palma.UI/");
        if (app.Resources.MergedDictionaries.Count == 0)
        {
            app.Resources.MergedDictionaries.Add(new ResourceInclude(baseUri)
            {
                Source = new Uri("avares://Innvt.Framework.Design/Themes/DesignTokens.axaml"),
            });
            app.Resources.MergedDictionaries.Add(new ResourceInclude(baseUri)
            {
                Source = new Uri("avares://Innvt.Framework.Design/Themes/PalmaBrandTokens.axaml"),
            });
            app.Resources.MergedDictionaries.Add(new ResourceInclude(baseUri)
            {
                Source = new Uri("avares://Palma.UI/Tokens/PalmaTheme.axaml"),
            });
        }

        if (app.Styles.Count == 0)
        {
            app.Styles.Add(new FluentTheme(null));
            app.Styles.Add(new StyleInclude(baseUri)
            {
                Source = new Uri("avares://Innvt.Framework.Design/Themes/InnvtTheme.axaml"),
            });
            app.Styles.Add(new StyleInclude(baseUri)
            {
                Source = new Uri("avares://Innvt.Framework.Avalonia/Themes/InnvtSpatialShell.axaml"),
            });
            app.Styles.Add(new StyleInclude(baseUri)
            {
                Source = new Uri("avares://Innvt.Framework.Avalonia/Themes/DisclosureAndNotice.axaml"),
            });
            app.Styles.Add(new StyleInclude(baseUri)
            {
                Source = new Uri("avares://Palma.UI/Tokens/PalmaStyles.axaml"),
            });
        }
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
        {
            var vm = PalmaShellViewModel.CreateForLiveSession();
            vm.ShowSimulatedTrafficLights = false;
            singleView.MainView = new MainShellView { DataContext = vm };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
