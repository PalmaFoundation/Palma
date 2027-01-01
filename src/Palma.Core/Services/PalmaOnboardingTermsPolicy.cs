// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Palma / Innvt contributors.

namespace Palma.Core.Services;

/// <summary>
/// Pure OpenSource onboarding terms-acceptance guard shared by Palma across both
/// <c>OpenSource</c> and <c>LocalSource</c> builds. Mirrors Innvt Framework Wave 34's
/// <c>RequiresInitialTermsAcceptance</c> so pre-Wave-33 <c>legacy-*</c> profiles never
/// silently bypass visual onboarding.
/// </summary>
public static class PalmaOnboardingTermsPolicy
{
    public const string CurrentTermsVersion = "palma-terms-2026.1";

    public static bool RequiresInitialTermsAcceptance(string? acceptedTermsVersion) =>
        string.IsNullOrWhiteSpace(acceptedTermsVersion)
        || acceptedTermsVersion.Trim().StartsWith("legacy-", StringComparison.OrdinalIgnoreCase);
}
