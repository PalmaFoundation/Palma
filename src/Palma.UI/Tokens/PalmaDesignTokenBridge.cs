// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using Innvt.Framework.Abstractions.Presentation;
using Innvt.Framework.Core.Presentation;

namespace Palma.UI.Tokens;

/// <summary>
/// Canonical Heritage Nilavilakku Maroon &amp; Antique Teak Glassmorphism token registry and Figma bridge
/// linking Palma's Figma file (GALFlbBm5JNJlBMMx0Upny) to Innvt Framework Wave 28's
/// <c>brands.palma</c> overlay in <c>design/tokens.json</c> and <c>PalmaBrandTokens.axaml</c>.
/// </summary>
public static class PalmaDesignTokenBridge
{
    public const string ProductName = "Palma";
    public const string ApplicationId = "com.palma.app";
    public const string SnapName = "palma";
    public const string FigmaFileKey = "GALFlbBm5JNJlBMMx0Upny";
    public const string FigmaSemanticCollectionId = "VariableCollectionId:2:9";

    // Locked Heritage Nilavilakku Maroon & Antique Teak Glassmorphism Palette (2026-12-28)
    public const string DarkMaroonHex = "#E05263";
    public const string DarkMaroonHighlightAndCardTextHex = "#F27A88";
    public const string DarkOnAccentHex = "#190508";
    public const string DarkAntiqueBrassHex = "#D4A373";
    public const string DarkStoryTealHex = "#5EEAD4";
    public const string DarkVerifiedGreenHex = "#34D399";
    public const string DarkCanvasHex = "#100B0C";

    public const string LightMaroonHex = "#9B1D34";
    public const string LightMaroonHoverHex = "#7E1428";
    public const string LightOnAccentHex = "#FFFFFF";
    public const string LightAntiqueBrassHex = "#7A532E";
    public const string LightStoryTealHex = "#0F766E";
    public const string LightVerifiedGreenHex = "#047857";
    public const string LightCanvasHex = "#FAF7F5";

    /// <summary>
    /// Evaluates WCAG AA/AAA brand contrast using locked Light Nilavilakku Maroon (#9B1D34 / #FFFFFF, 8.02:1 AAA)
    /// and locked Dark Heritage Maroon (#E05263 / #190508, 5.21:1 AA).
    /// </summary>
    public static DesignBrandOverlayProfile CreateWcagBrandOverlayProfile() => new(
        SchemaVersion: 1,
        PaletteMode: DesignTokenBrandOverlayEvaluator.BrandOverlayModeV1,
        Accent: new DesignBrandColorPair(LightMaroonHex, DarkMaroonHex),
        OnAccent: new DesignBrandColorPair(LightOnAccentHex, DarkOnAccentHex),
        Name: ProductName,
        Description: "Palma Heritage Nilavilakku Maroon & Antique Teak Glassmorphism.");

    public static DesignBrandOverlayEvaluationResult EvaluateWcagOverlay() =>
        DesignTokenBrandOverlayEvaluator.EvaluateBrandOverlay(CreateWcagBrandOverlayProfile());

    public static DesignFigmaBridgeValidationResult ValidateFigmaBridge(
        IReadOnlySet<string> canonicalColorRoles,
        string expectedTokenSourceSha256)
    {
        var entries = new DesignFigmaVariableBridgeEntry[]
        {
            new("Accent", FigmaSemanticCollectionId, $"{FigmaFileKey}:color/accent/maroon:light", "Light", expectedTokenSourceSha256, DesignFeatureReviewTag.Pending),
            new("Accent", FigmaSemanticCollectionId, $"{FigmaFileKey}:color/accent/maroon:dark", "Dark", expectedTokenSourceSha256, DesignFeatureReviewTag.Pending),
            new("OnAccent", FigmaSemanticCollectionId, $"{FigmaFileKey}:color/accent/on-maroon:light", "Light", expectedTokenSourceSha256, DesignFeatureReviewTag.Pending),
            new("OnAccent", FigmaSemanticCollectionId, $"{FigmaFileKey}:color/accent/on-maroon:dark", "Dark", expectedTokenSourceSha256, DesignFeatureReviewTag.Pending),
        };
        return DesignTokenBrandOverlayEvaluator.ValidateFigmaVariableBridge(entries, canonicalColorRoles, expectedTokenSourceSha256);
    }
}
