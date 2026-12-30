// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;

namespace Palma.UI.Controls;

/// <summary>
/// Reusable 24x24 (r=8) Courtyard-Roof &amp; Nilavilakku Flame Logo Slot mirroring Figma master 3:2.
/// Enables a single atomic asset swap once Human delivers final custom Logo/Palma.svg.
/// </summary>
public sealed class PalmaLogoSlot : ContentControl
{
    public static readonly StyledProperty<double> SlotSizeProperty =
        AvaloniaProperty.Register<PalmaLogoSlot, double>(nameof(SlotSize), 24d);

    public static readonly StyledProperty<bool> ShowBadgeContainerProperty =
        AvaloniaProperty.Register<PalmaLogoSlot, bool>(nameof(ShowBadgeContainer), true);

    public double SlotSize
    {
        get => GetValue(SlotSizeProperty);
        set => SetValue(SlotSizeProperty, value);
    }

    public bool ShowBadgeContainer
    {
        get => GetValue(ShowBadgeContainerProperty);
        set => SetValue(ShowBadgeContainerProperty, value);
    }

    public PalmaLogoSlot()
    {
        RebuildVisual();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SlotSizeProperty || change.Property == ShowBadgeContainerProperty)
            RebuildVisual();
    }

    private void RebuildVisual()
    {
        var iconDim = ShowBadgeContainer ? Math.Max(14d, SlotSize - 6d) : SlotSize;
        var canvas = new Canvas
        {
            Width = 24,
            Height = 24,
        };

        var flame = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M12,2.5 C13.8,5.1 14.5,7.1 12,9.5 C9.5,7.1 10.2,5.1 12,2.5 Z"),
        };
        flame.Bind(Shape.FillProperty, this.GetResourceObservable("InnvtBrandSecondaryBrush"));

        var roof = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M4.5,12.8 L12,8.4 L19.5,12.8"),
            StrokeThickness = 2.0,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
        };
        roof.Bind(Shape.StrokeProperty, this.GetResourceObservable("InnvtAccentBrush"));

        var roots = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M12,10.6 L12,20.5 M7.5,16.8 C9.2,15.3 10.6,14.7 12,14.7 C13.4,14.7 14.8,15.3 16.5,16.8 M6,20.5 L18,20.5"),
            StrokeThickness = 1.8,
            StrokeLineCap = PenLineCap.Round,
        };
        roots.Bind(Shape.StrokeProperty, this.GetResourceObservable("PalmaAccentCardTextBrush"));

        canvas.Children.Add(flame);
        canvas.Children.Add(roof);
        canvas.Children.Add(roots);

        var viewbox = new Viewbox
        {
            Width = iconDim,
            Height = iconDim,
            Child = canvas,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

        if (!ShowBadgeContainer)
        {
            Content = viewbox;
            return;
        }

        var badge = new Border
        {
            Width = SlotSize,
            Height = SlotSize,
            CornerRadius = new CornerRadius(Math.Min(10d, SlotSize / 3d)),
            BorderThickness = new Thickness(1),
            Child = viewbox,
        };
        badge.Bind(Border.BackgroundProperty, this.GetResourceObservable("InnvtAccentSoftBrush"));
        badge.Bind(Border.BorderBrushProperty, this.GetResourceObservable("InnvtAccentBorderBrush"));
        Content = badge;
    }
}
