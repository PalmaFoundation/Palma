// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using SkiaSharp;
using Palma.UI;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Palma.UI.Tests;

public static class HeadlessAvaloniaHarness
{
    private static readonly object Gate = new();
    private static bool _initialized;

    public static void EnsureInitialized()
    {
        if (_initialized)
            return;

        lock (Gate)
        {
            if (_initialized)
                return;

            AppBuilder.Configure<PalmaApp>()
                .WithInterFont()
                .UseSkia()
                .UseHarfBuzz()
                .UseHeadless(new AvaloniaHeadlessPlatformOptions
                {
                    UseHeadlessDrawing = false,
                })
                .SetupWithoutStarting();

            _initialized = true;
        }
    }

    public static SKBitmap RenderRetina2xToPng(
        Control content,
        int widthDips,
        int heightDips,
        ThemeVariant theme,
        string outputPngPath)
    {
        EnsureInitialized();

        if (Application.Current is not null)
            Application.Current.RequestedThemeVariant = theme;

        var pixelWidth = widthDips * 2;
        var pixelHeight = heightDips * 2;

        var frameBorder = new Border
        {
            Width = widthDips,
            Height = heightDips,
            ClipToBounds = true,
            Child = content,
        };

        var hostRoot = new Viewbox
        {
            Width = pixelWidth,
            Height = pixelHeight,
            Stretch = Avalonia.Media.Stretch.Uniform,
            Child = frameBorder,
        };

        var window = new Window
        {
            Width = pixelWidth,
            Height = pixelHeight,
            RequestedThemeVariant = theme,
            Content = hostRoot,
        };

        try
        {
            window.Show();
            window.Measure(new Size(pixelWidth, pixelHeight));
            window.Arrange(new Rect(0, 0, pixelWidth, pixelHeight));
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();

            using var rtb = new RenderTargetBitmap(new PixelSize(pixelWidth, pixelHeight), new Vector(96, 96));
            rtb.Render(window);

            var dir = Path.GetDirectoryName(outputPngPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

#pragma warning disable CS0618
            using (var fs = File.Create(outputPngPath))
                rtb.Save(fs);
#pragma warning restore CS0618

            using var stream = File.OpenRead(outputPngPath);
            var decoded = SKBitmap.Decode(stream);
            Assert.NotNull(decoded);
            Assert.Equal(pixelWidth, decoded.Width);
            Assert.Equal(pixelHeight, decoded.Height);
            return decoded;
        }
        finally
        {
            frameBorder.Child = null;
            hostRoot.Child = null;
            window.Content = null;
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }
}
