// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using System.Security.Cryptography;
using System.Text.Json;
using Palma.UI.Tokens;

namespace Palma.Architecture.Tests;

/// <summary>
/// Automated ecosystem governance &amp; boundary guard tests for Palma:
/// 1. Strict ava-only naming (zero retired legacy identifiers);
/// 2. Zero InnvtSpatialShell forks &amp; direct consumption of Framework PalmaBrandTokens.axaml;
/// 3. Framework Wave 31 brands.palma token parity &amp; WCAG AA/AAA validation;
/// 4. Wave 31 PublicSource.json, tokens.json &amp; libava_mobile_ffi.dylib SHA-256 lockstep verification;
/// 5. Culture-pack separation &amp; zero biometric face-recognition dependencies in Domain.
/// </summary>
public sealed class ArchitectureGuardTests
{
    private static string ResolveAppRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Palma.slnx")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate Palma.slnx root directory.");
    }

    [Fact]
    public void Zero_Retired_Legacy_Identifiers_In_App_Repository()
    {
        var appRoot = ResolveAppRoot();
        var bannedA = new string(['j', 'o', 'v', 'i', 't', 'h']);
        var bannedB = new string(['n', 'e', 'x', 'u', 's']);
        var bannedC = new string(['t', 'h', 'a', 'r', 'a', 'v', 'a', 'd']);
        var violations = new List<string>();

        foreach (var file in Directory.EnumerateFiles(appRoot, "*.*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(appRoot, file);
            if (rel.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ||
                rel.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) ||
                rel.StartsWith(".artifacts", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (rel.Contains(bannedA, StringComparison.OrdinalIgnoreCase) ||
                rel.Contains(bannedB, StringComparison.OrdinalIgnoreCase) ||
                rel.Contains(bannedC, StringComparison.OrdinalIgnoreCase))
            {
                violations.Add($"Path contains banned identifier: {rel}");
            }

            var ext = Path.GetExtension(file);
            if (ext is ".cs" or ".axaml" or ".csproj" or ".props" or ".targets" or ".json" or ".slnx" or ".plist" or ".xml")
            {
                var content = File.ReadAllText(file);
                if (content.Contains(bannedA, StringComparison.OrdinalIgnoreCase) ||
                    content.Contains(bannedB, StringComparison.OrdinalIgnoreCase) ||
                    content.Contains(bannedC, StringComparison.OrdinalIgnoreCase))
                {
                    violations.Add($"Content contains banned identifier: {rel}");
                }
            }
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void Zero_InnvtSpatialShell_Forks_And_Direct_Framework_Brand_Tokens_Used()
    {
        var appRoot = ResolveAppRoot();
        var uiRoot = Path.Combine(appRoot, "src", "Palma.UI");
        var appAxaml = File.ReadAllText(Path.Combine(uiRoot, "App.axaml"));
        var mainShellAxaml = File.ReadAllText(Path.Combine(uiRoot, "Views", "MainShellView.axaml"));

        Assert.Contains("avares://Innvt.Framework.Design/Themes/PalmaBrandTokens.axaml", appAxaml, StringComparison.Ordinal);
        Assert.Contains("avares://Innvt.Framework.Avalonia/Themes/InnvtSpatialShell.axaml", appAxaml, StringComparison.Ordinal);
        Assert.Contains("<fw:InnvtSpatialShell", mainShellAxaml, StringComparison.Ordinal);

        // Zero local forks of InnvtSpatialShell anywhere under src/
        var shellForks = Directory.EnumerateFiles(Path.Combine(appRoot, "src"), "*SpatialShell*.cs", SearchOption.AllDirectories)
            .ToList();
        Assert.Empty(shellForks);

        // Zero Ava Rust source copying anywhere under Repositories/App
        var rustFiles = Directory.EnumerateFiles(appRoot, "*.rs", SearchOption.AllDirectories).ToList();
        Assert.Empty(rustFiles);
    }

    [Fact]
    public void Framework_Design_Tokens_Registers_Exact_Palma_Heritage_Brand_And_Wcag_Passes()
    {
        var appRoot = ResolveAppRoot();
        var frameworkTokensPath = Path.GetFullPath(Path.Combine(appRoot, "..", "..", "..", "Framework", "design", "tokens.json"));
        Assert.True(File.Exists(frameworkTokensPath), $"Expected Framework tokens.json at {frameworkTokensPath}");

        using var doc = JsonDocument.Parse(File.ReadAllText(frameworkTokensPath));
        var palma = doc.RootElement.GetProperty("brands").GetProperty("palma");

        Assert.Equal("#9B1D34", palma.GetProperty("Accent").GetProperty("light").GetString());
        Assert.Equal("#E05263", palma.GetProperty("Accent").GetProperty("dark").GetString());
        Assert.Equal("#7E1428", palma.GetProperty("AccentHover").GetProperty("light").GetString());
        Assert.Equal("#F27A88", palma.GetProperty("AccentHover").GetProperty("dark").GetString());
        Assert.Equal("#FFFFFF", palma.GetProperty("OnAccent").GetProperty("light").GetString());
        Assert.Equal("#190508", palma.GetProperty("OnAccent").GetProperty("dark").GetString());
        Assert.Equal("#7A532E", palma.GetProperty("Secondary").GetProperty("light").GetString());
        Assert.Equal("#D4A373", palma.GetProperty("Secondary").GetProperty("dark").GetString());
        Assert.Equal("#FAF7F5", palma.GetProperty("Canvas").GetProperty("light").GetString());
        Assert.Equal("#100B0C", palma.GetProperty("Canvas").GetProperty("dark").GetString());

        var eval = PalmaDesignTokenBridge.EvaluateWcagOverlay();
        Assert.True(
            eval.IsValid,
            $"Brand overlay WCAG evaluation failed: {eval.RefusalReason} (light={eval.LightContrastRatio:F2}, dark={eval.DarkContrastRatio:F2})");
        Assert.True(eval.LightContrastRatio >= 7.0, $"Light Maroon contrast {eval.LightContrastRatio:F2} expected WCAG AAA >= 7.0:1");
        Assert.True(eval.DarkContrastRatio >= 4.5, $"Dark Maroon contrast {eval.DarkContrastRatio:F2} below WCAG AA 4.5:1");
    }

    [Fact]
    public void Framework_Wave31_PublicSource_Tokens_And_AvaDylib_Pins_Match_Sha256()
    {
        var appRoot = ResolveAppRoot();
        var pinPath = Path.Combine(appRoot, "eng", "FrameworkPin.json");
        var publicSourcePath = Path.GetFullPath(Path.Combine(appRoot, "..", "..", "..", "Framework", "eng", "PublicSource.json"));
        var tokensPath = Path.GetFullPath(Path.Combine(appRoot, "..", "..", "..", "Framework", "design", "tokens.json"));
        var avaDylibPath = Path.GetFullPath(Path.Combine(appRoot, "..", "..", "..", "Framework", "artifacts", "native", "ava", "osx-arm64", "libava_mobile_ffi.dylib"));

        Assert.True(File.Exists(pinPath), $"Expected FrameworkPin.json at {pinPath}");
        Assert.True(File.Exists(publicSourcePath), $"Expected Framework PublicSource.json at {publicSourcePath}");
        Assert.True(File.Exists(tokensPath), $"Expected Framework tokens.json at {tokensPath}");
        Assert.True(File.Exists(avaDylibPath), $"Expected Framework libava_mobile_ffi.dylib at {avaDylibPath}");

        using var pinDoc = JsonDocument.Parse(File.ReadAllText(pinPath));
        var pinnedPublicHash = pinDoc.RootElement.GetProperty("frameworkPublicSourceJsonSha256").GetString();
        var pinnedTokensHash = pinDoc.RootElement.GetProperty("frameworkDesignTokensSha256").GetString();
        var pinnedAvaHash = pinDoc.RootElement.GetProperty("avaNativeFfiOsxArm64Sha256").GetString();

        var actualPublicHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(publicSourcePath))).ToLowerInvariant();
        var actualTokensHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(tokensPath))).ToLowerInvariant();
        var actualAvaHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(avaDylibPath))).ToLowerInvariant();

        Assert.Equal(pinnedPublicHash, actualPublicHash);
        Assert.Equal(pinnedTokensHash, actualTokensHash);
        Assert.Equal(pinnedAvaHash, actualAvaHash);
    }

    [Fact]
    public void Domain_Models_Contain_Zero_Hardcoded_Regional_Kinship_Strings_Or_Biometric_Face_Packages()
    {
        var appRoot = ResolveAppRoot();
        var domainFile = Path.Combine(appRoot, "src", "Palma.Core", "Domain", "FamilyDomainModels.cs");
        var domainText = File.ReadAllText(domainFile);

        Assert.DoesNotContain("Valyachan", domainText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Ammamma", domainText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Thaimaman", domainText, StringComparison.OrdinalIgnoreCase);

        foreach (var csproj in Directory.EnumerateFiles(Path.Combine(appRoot, "src"), "*.csproj", SearchOption.AllDirectories))
        {
            var xml = File.ReadAllText(csproj);
            Assert.DoesNotContain("FaceRecognition", xml, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("InsightFace", xml, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Dlib", xml, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void MacOS_Bundle_Identity_Is_Explicit_Palma_With_Zero_Legacy_Keychain_Calls()
    {
        var appRoot = ResolveAppRoot();
        var directoryBuildProps = File.ReadAllText(Path.Combine(appRoot, "Directory.Build.props"));
        var appAxaml = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.UI", "App.axaml"));
        var appAxamlCs = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.UI", "App.axaml.cs"));
        var desktopCsproj = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.Desktop", "Palma.Desktop.csproj"));
        var desktopProgram = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.Desktop", "Program.cs"));
        var mainShellAxaml = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.UI", "Views", "MainShellView.axaml"));
        var infoPlist = File.ReadAllText(Path.Combine(appRoot, "packaging", "macos", "Info.plist"));

        Assert.Contains("<InnvtApplicationDisplayName>Palma</InnvtApplicationDisplayName>", directoryBuildProps, StringComparison.Ordinal);
        Assert.Contains("<InnvtEnforceAppIdentity>true</InnvtEnforceAppIdentity>", directoryBuildProps, StringComparison.Ordinal);
        Assert.Contains("Name=\"Palma\"", appAxaml, StringComparison.Ordinal);
        Assert.Contains("InnvtApplicationConfigurator.Configure", appAxamlCs, StringComparison.Ordinal);
        Assert.Contains("Innvt.Framework.Avalonia.Desktop.csproj", desktopCsproj, StringComparison.Ordinal);
        Assert.Contains("InnvtDesktopBootstrap.StartDesktopLifetime", desktopProgram, StringComparison.Ordinal);
        Assert.Contains("InnvtDesktopLifecycleCoordinator", desktopProgram, StringComparison.Ordinal);
        Assert.Contains("DesktopShutdownDrainCoordinator", desktopProgram, StringComparison.Ordinal);
        Assert.Contains("SearchCommand=\"{Binding ToggleQuickSearchCommand}\"", mainShellAxaml, StringComparison.Ordinal);
        Assert.Contains("ReserveMacOsTrafficLightInset=\"{Binding ReserveMacOsTrafficLightInset}\"", mainShellAxaml, StringComparison.Ordinal);
        Assert.Contains("<key>CFBundleName</key>\n  <string>Palma</string>", infoPlist.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("<key>CFBundleDisplayName</key>\n  <string>Palma</string>", infoPlist.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);

        foreach (var file in Directory.EnumerateFiles(Path.Combine(appRoot, "src"), "*.cs", SearchOption.AllDirectories))
        {
            var code = File.ReadAllText(file);
            Assert.DoesNotContain("SecItem", code, StringComparison.Ordinal);
            Assert.DoesNotContain("SecKeychain", code, StringComparison.Ordinal);
            Assert.DoesNotContain("/usr/bin/security", code, StringComparison.Ordinal);
            Assert.DoesNotContain("Avalonia Application", code, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void License_And_ThirdParty_Notices_Are_Wired_Embedded_And_Complete()
    {
        var appRoot = ResolveAppRoot();
        var repoRoot = Path.GetFullPath(Path.Combine(appRoot, "..", ".."));

        var licensePath = Path.Combine(repoRoot, "LICENSE");
        var noticesPath = Path.Combine(repoRoot, "THIRD_PARTY_NOTICES.md");
        Assert.True(File.Exists(licensePath), $"Expected Palma MIT LICENSE at {licensePath}");
        Assert.True(File.Exists(noticesPath), $"Expected Palma THIRD_PARTY_NOTICES.md at {noticesPath}");

        var licenseText = File.ReadAllText(licensePath);
        Assert.Contains("MIT License", licenseText, StringComparison.Ordinal);
        Assert.Contains("Palma", licenseText, StringComparison.Ordinal);

        var noticesText = File.ReadAllText(noticesPath);
        foreach (var requiredComponent in new[]
        {
            "Innvt Framework",
            "MPL-2.0",
            "libava_mobile_ffi",
            "MemKernel",
            "SQLCipher",
            "4.19.0",
            "SQLitePCLRaw",
            "LibTomCrypt",
            "Avalonia UI",
            "SkiaSharp",
            "CommunityToolkit.Mvvm",
            "OFL-1.1",
            "Material Icons",
            "Unicode-3.0",
        })
        {
            Assert.Contains(requiredComponent, noticesText, StringComparison.Ordinal);
        }

        // Verify ApplicationNotices.props is wired in Palma.UI and embedded into Palma.UI.dll
        var uiCsproj = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.UI", "Palma.UI.csproj"));
        Assert.Contains("<InnvtApplicationNoticeResourcePrefix>Palma.UI.Notices</InnvtApplicationNoticeResourcePrefix>", uiCsproj, StringComparison.Ordinal);
        Assert.Contains("<InnvtApplicationNoticePackagePrefix>dependency-licenses/innvt-framework</InnvtApplicationNoticePackagePrefix>", uiCsproj, StringComparison.Ordinal);
        Assert.Contains("ApplicationNotices.props", uiCsproj, StringComparison.Ordinal);

        var uiResources = typeof(Palma.UI.PalmaApp).Assembly.GetManifestResourceNames();
        foreach (var requiredResource in new[]
        {
            "Palma.UI.Notices.LICENSE",
            "Palma.UI.Notices.NOTICE",
            "Palma.UI.Notices.Licenses.MPL-2.0.txt",
            "Palma.UI.Notices.Licenses.Apache-2.0.txt",
            "Palma.UI.Notices.Licenses.Kanakkupilla-MIT.txt",
            "Palma.UI.Notices.Notices.Ava-Native-FFI.txt",
            "Palma.UI.Notices.SQLitePCLRaw.Core.LICENSE.TXT",
        })
        {
            Assert.Contains(requiredResource, uiResources);
        }

        // Verify every app head (Desktop, iOS, Android) packages Palma LICENSE + THIRD_PARTY_NOTICES.md
        foreach (var headCsproj in new[]
        {
            Path.Combine(appRoot, "src", "Palma.Desktop", "Palma.Desktop.csproj"),
            Path.Combine(appRoot, "src", "Palma.iOS", "Palma.iOS.csproj"),
            Path.Combine(appRoot, "src", "Palma.Android", "Palma.Android.csproj"),
        })
        {
            var xml = File.ReadAllText(headCsproj);
            Assert.Contains("LICENSE", xml, StringComparison.Ordinal);
            Assert.Contains("THIRD_PARTY_NOTICES.md", xml, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Step10_And_Step16_Oss_Boundary_Cve_Pins_And_Sanitized_Governance_Are_Enforced()
    {
        var appRoot = ResolveAppRoot();
        var repoRoot = Path.GetFullPath(Path.Combine(appRoot, "..", ".."));
        var websiteRoot = Path.Combine(repoRoot, "Repositories", "Website");

        var buildProps = File.ReadAllText(Path.Combine(appRoot, "Directory.Build.props"));
        var pkgProps = File.ReadAllText(Path.Combine(appRoot, "Directory.Packages.props"));
        var infraCsproj = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.Infrastructure", "Palma.Infrastructure.csproj"));

        // GH-205 3-Mode OSS Boundary
        Assert.Contains("Innvt.ConsumerMode.props", buildProps, StringComparison.Ordinal);
        Assert.Contains("InnvtConsumerRepoRoot", buildProps, StringComparison.Ordinal);
        Assert.Contains("OpenSource", buildProps, StringComparison.Ordinal);

        // Transitive CVE Pinning (CVE-2026-63569 + CVE-2026-128145)
        Assert.Contains("<CentralPackageTransitivePinningEnabled>true</CentralPackageTransitivePinningEnabled>", pkgProps, StringComparison.Ordinal);
        Assert.Contains("BouncyCastle.Cryptography", pkgProps, StringComparison.Ordinal);
        Assert.Contains("2.7.0", pkgProps, StringComparison.Ordinal);
        Assert.Contains("Microsoft.Bcl.Cryptography", pkgProps, StringComparison.Ordinal);
        Assert.Contains("10.0.16", pkgProps, StringComparison.Ordinal);

        // Step 16 CNSA 2.0 PQC Contract Wiring
        Assert.Contains("Innvt.Framework.Contracts.Crypto", infraCsproj, StringComparison.Ordinal);
        Assert.Equal("INNVTKE1", Palma.Infrastructure.Storage.PalmaPqcBackupService.EnvelopeFormat);
        Assert.Equal("palma-backup-v1", Palma.Infrastructure.Storage.PalmaPqcBackupService.SignatureContext);

        // Sanitized governance & Deployment files across App, Website & Deployment: 0 personal home paths
        var forbiddenHomePrefix = "/" + "Users/";
        foreach (var govFile in new[]
        {
            Path.Combine(appRoot, ".github", "CODEOWNERS"),
            Path.Combine(appRoot, ".gitignore"),
            Path.Combine(appRoot, ".github", "workflows", "zero-leak-ci.yml"),
            Path.Combine(appRoot, ".github", "hooks", "pre-push-zero-leak.sh"),
            Path.Combine(appRoot, "SECURITY.md"),
            Path.Combine(appRoot, "LICENSE"),
            Path.Combine(appRoot, "NOTICE"),
            Path.Combine(appRoot, "nuget.config"),
            Path.Combine(websiteRoot, ".github", "CODEOWNERS"),
            Path.Combine(websiteRoot, ".gitignore"),
            Path.Combine(websiteRoot, ".github", "workflows", "zero-leak-ci.yml"),
            Path.Combine(websiteRoot, ".github", "hooks", "pre-push-zero-leak.sh"),
            Path.Combine(repoRoot, "Deployment", "README.md"),
            Path.Combine(repoRoot, "Deployment", "credentials.md"),
            Path.Combine(repoRoot, "Deployment", "release-runbook.md"),
            Path.Combine(repoRoot, "Deployment", "_private", "README.md"),
        })
        {
            Assert.True(File.Exists(govFile), $"Expected governance/deployment file at {govFile}");
            var text = File.ReadAllText(govFile);
            Assert.DoesNotContain(forbiddenHomePrefix, text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Wave33_Shared_Onboarding_Backup_WhatsNew_Exclusive_Gateway_And_PrePush_Hook_Are_Enforced()
    {
        var appRoot = ResolveAppRoot();
        var repoRoot = Path.GetFullPath(Path.Combine(appRoot, "..", ".."));
        var websiteRoot = Path.Combine(repoRoot, "Repositories", "Website");

        var mainShellAxaml = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.UI", "Views", "MainShellView.axaml"));
        var vaultViewAxaml = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.UI", "Views", "VaultCirclesView.axaml"));
        var appAxamlCs = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.UI", "App.axaml.cs"));
        var desktopProgram = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.Desktop", "Program.cs"));
        var agentsMd = File.ReadAllText(Path.Combine(repoRoot, "AGENTS.md"));

        // Adopt Framework Wave 33/38 shared onboarding, live backup destination settings, expandable terms, and What's New controls
        Assert.Contains("<fw:InnvtOnboardingFlowHost", mainShellAxaml, StringComparison.Ordinal);
        Assert.Contains("<fw:InnvtWhatsNewDialog", mainShellAxaml, StringComparison.Ordinal);
        Assert.Contains("<fw:InnvtBackupDestinationSettingsView", mainShellAxaml, StringComparison.Ordinal);
        Assert.Contains("<fw:InnvtExpandableAgreementCard", mainShellAxaml, StringComparison.Ordinal);
        Assert.Contains("ActiveStage=\"{Binding ActiveStartupStage}\"", mainShellAxaml, StringComparison.Ordinal);

        // Settings re-entry commands exposed cleanly
        Assert.Contains("OpenBackupSettingsCommand", vaultViewAxaml, StringComparison.Ordinal);
        Assert.Contains("CreatePqcBackupSnapshotCommand", vaultViewAxaml, StringComparison.Ordinal);
        Assert.Contains("OpenWhatsNewCommand", vaultViewAxaml, StringComparison.Ordinal);
        Assert.Contains("OpenTermsDialogCommand", vaultViewAxaml, StringComparison.Ordinal);

        // Cross-platform live startup gate wired on Desktop AND Mobile hosts
        Assert.Contains("PalmaShellViewModel.CreateForLiveSession", appAxamlCs, StringComparison.Ordinal);
        Assert.Contains("PalmaShellViewModel.CreateForLiveSession", desktopProgram, StringComparison.Ordinal);

        // 2026-12-30 SharedServices <-> Framework Exclusive Gateway Rule: ZERO direct SharedServices calls in Palma client code!
        foreach (var file in Directory.EnumerateFiles(Path.Combine(appRoot, "src"), "*.*", SearchOption.AllDirectories))
        {
            var ext = Path.GetExtension(file);
            if (ext is ".cs" or ".axaml" or ".csproj")
            {
                var content = File.ReadAllText(file);
                Assert.DoesNotContain("SharedServices", content, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("Innvt.SharedServices", content, StringComparison.OrdinalIgnoreCase);
            }
        }

        Assert.Contains("SharedServices", agentsMd, StringComparison.Ordinal);
        Assert.Contains("Exclusive Gateway", agentsMd, StringComparison.Ordinal);

        // Canonical pre-push-zero-leak.sh SHA-256 synced in Repositories/App (matches Innvt/GitHub template)
        const string expectedAppPrePushSha = "6b541329f9a27d83509682024d27158f96aa9e6367c9758922b15ec9dd61d909";
        foreach (var hookPath in new[]
        {
            Path.Combine(appRoot, ".github", "hooks", "pre-push-zero-leak.sh"),
            Path.Combine(appRoot, ".githooks", "pre-push"),
        })
        {
            Assert.True(File.Exists(hookPath), $"Expected pre-push hook at {hookPath}");
            var actualHash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(hookPath)));
            Assert.Equal(expectedAppPrePushSha, actualHash);
        }

        // Website pre-push hook presence preserved (Website repo stays untouched during App-only waves)
        Assert.True(File.Exists(Path.Combine(websiteRoot, ".github", "hooks", "pre-push-zero-leak.sh")));
        Assert.True(File.Exists(Path.Combine(websiteRoot, ".githooks", "pre-push")));
    }

    [Fact]
    public void Wave34_Calm_StartupRecovery_GateOverlay_And_ResetForFreshStart_Are_Enforced()
    {
        var appRoot = ResolveAppRoot();
        var mainShellAxaml = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.UI", "Views", "MainShellView.axaml"));
        var mainShellCs = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.UI", "Views", "MainShellView.axaml.cs"));
        var coordinatorCs = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.Infrastructure", "Storage", "PalmaOnboardingBackupCoordinator.cs"));
        var desktopProgram = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.Desktop", "Program.cs"));

        Assert.Contains("<fwonb:InnvtStartupGateOverlayHost", mainShellAxaml, StringComparison.Ordinal);
        Assert.Contains("<fw:InnvtStartupRecoveryHost", mainShellAxaml, StringComparison.Ordinal);
        Assert.Contains("DetailDiagnostics=\"{Binding StartupRecoveryDiagnostics}\"", mainShellAxaml, StringComparison.Ordinal);
        Assert.Contains("QuitCommand=\"{Binding QuitApplicationCommand}\"", mainShellAxaml, StringComparison.Ordinal);
        Assert.Contains("StartupRecoveryHost.LogoContent", mainShellCs, StringComparison.Ordinal);
        Assert.Contains("ResetForFreshStart()", coordinatorCs, StringComparison.Ordinal);
        Assert.Contains("QuitRequestedCallback", desktopProgram, StringComparison.Ordinal);

        // Visible calm startup recovery copy MUST stay jargon-free
        var visibleCopy = $"{Palma.Infrastructure.Storage.PalmaOnboardingBackupCoordinator.CalmRecoveryTitle} {Palma.Infrastructure.Storage.PalmaOnboardingBackupCoordinator.CalmRecoverySummary}";
        Assert.DoesNotContain("keychain", visibleCopy, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("sqlcipher", visibleCopy, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("vault", visibleCopy, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Wave35_ZeroLoss_Migrations_Rekey_CustodyUpgrade_RestoreFromBackup_And_Sdk_10_0_405_Are_Enforced()
    {
        var appRoot = ResolveAppRoot();
        var globalJson = File.ReadAllText(Path.Combine(appRoot, "global.json"));
        var vaultStoreCs = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.Infrastructure", "Storage", "PalmaVaultStore.cs"));
        var mainShellAxaml = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.UI", "Views", "MainShellView.axaml"));

        // Toolchain lockstep: .NET 10.0.405
        Assert.Contains("\"10.0.405\"", globalJson, StringComparison.Ordinal);

        // Zero-loss migrations, SQLCipher StateChange re-keying, Rekey coordinator, Custody upgrade & OpenSource contract parity
        Assert.Contains("InnvtDatabaseMigrationRunner", vaultStoreCs, StringComparison.Ordinal);
        Assert.Contains("InnvtDatabaseMigrationSnapshotGuard", vaultStoreCs, StringComparison.Ordinal);
        Assert.Contains("InnvtDatabaseRekeyCoordinator", vaultStoreCs, StringComparison.Ordinal);
        Assert.Contains("CustodyUpgradeMasterKeyProvider", vaultStoreCs, StringComparison.Ordinal);
        Assert.Contains("InnvtContractDatabaseMigrationRunner", vaultStoreCs, StringComparison.Ordinal);
        Assert.Contains("InnvtContractDatabaseRekeyCoordinator", vaultStoreCs, StringComparison.Ordinal);
        Assert.Contains("conn.StateChange +=", vaultStoreCs, StringComparison.Ordinal);

        // Wave 35/36 calm startup recovery RestoreFromBackup + DowngradeRequired bindings (ZERO Archive & Start Fresh!)
        Assert.Contains("CanRestoreFromBackup=\"{Binding CanRestoreFromBackup}\"", mainShellAxaml, StringComparison.Ordinal);
        Assert.Contains("BackupSummaryPreview=\"{Binding StartupRecoveryBackupPreview}\"", mainShellAxaml, StringComparison.Ordinal);
        Assert.Contains("RestoreFromBackupCommand=\"{Binding RestoreFromBackupCommand}\"", mainShellAxaml, StringComparison.Ordinal);
        Assert.Contains("CanRetry=\"{Binding CanRetryStartupRecovery}\"", mainShellAxaml, StringComparison.Ordinal);
        Assert.Contains("DeleteTemporarySnapshotAfterVerifiedSuccess", vaultStoreCs, StringComparison.Ordinal);

        // Wave 36 Zero-Garbage Recovery Mandate: ZERO Archive & Start Fresh / recovery-archives / lost-key anywhere in src/!
        var forbiddenWave36Tokens = new[]
        {
            "ArchiveAndStartFresh",
            "Archive & Start Fresh",
            "PART_ArchiveButton",
            "PART_ArchiveConfirmBanner",
            "CanArchiveAndStartFresh",
            "ArchiveDestinationPreview",
            "ArchiveLocalDataAndResetForFreshStart",
            "recovery-archives",
            "lost-key",
            "ProfileArchiveCoordinator",
            "safely archive",
        };
        var archiveViolations = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(appRoot, "src"), "*.*", SearchOption.AllDirectories))
        {
            var ext = Path.GetExtension(file);
            if (ext is ".cs" or ".axaml" or ".csproj")
            {
                var content = File.ReadAllText(file);
                foreach (var token in forbiddenWave36Tokens)
                {
                    if (content.Contains(token, StringComparison.OrdinalIgnoreCase))
                    {
                        archiveViolations.Add($"{Path.GetRelativePath(appRoot, file)} contains forbidden Wave 36 token '{token}'");
                    }
                }
            }
        }

        Assert.Empty(archiveViolations);

        // All Wave 35/36 visible recovery copy MUST stay strictly jargon-free
        var wave35Copy = string.Join(" ",
            Palma.Infrastructure.Storage.PalmaOnboardingBackupCoordinator.CalmRecoveryTitle,
            Palma.Infrastructure.Storage.PalmaOnboardingBackupCoordinator.CalmRecoverySummary,
            Palma.Infrastructure.Storage.PalmaOnboardingBackupCoordinator.DowngradeRecoveryTitle,
            Palma.Infrastructure.Storage.PalmaOnboardingBackupCoordinator.DowngradeRecoverySummary,
            Palma.Infrastructure.Storage.PalmaOnboardingBackupCoordinator.MigrationRestoredTitle,
            Palma.Infrastructure.Storage.PalmaOnboardingBackupCoordinator.MigrationRestoredSummary,
            Palma.Infrastructure.Storage.PalmaOnboardingBackupCoordinator.BackupAvailableTitle,
            Palma.Infrastructure.Storage.PalmaOnboardingBackupCoordinator.BackupAvailableSummary);
        Assert.DoesNotContain("keychain", wave35Copy, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("sqlcipher", wave35Copy, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("vault", wave35Copy, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Wave37_Draggable_Overlay_Chrome_Calm_Terms_And_Honest_LocalFirst_Copy_Are_Enforced()
    {
        var appRoot = ResolveAppRoot();
        var appAxaml = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.UI", "App.axaml"));
        var appAxamlCs = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.UI", "App.axaml.cs"));
        var mainShellAxaml = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.UI", "Views", "MainShellView.axaml"));
        var mainShellCs = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.UI", "Views", "MainShellView.axaml.cs"));

        // 1. Calm disclosure theme loaded in BOTH XAML and ApplySharedTheme
        Assert.Contains("avares://Innvt.Framework.Avalonia/Themes/DisclosureAndNotice.axaml", appAxaml, StringComparison.Ordinal);
        Assert.Contains("avares://Innvt.Framework.Avalonia/Themes/DisclosureAndNotice.axaml", appAxamlCs, StringComparison.Ordinal);

        // 2. Google-style TermsHighlights, FullTermsBody, FullTermsUrl & Wave 38.1 shared InnvtOverlayDragHelper wired
        Assert.Contains("TermsHighlights=\"{Binding OnboardingTermsHighlights}\"", mainShellAxaml, StringComparison.Ordinal);
        Assert.Contains("FullTermsBody=\"{Binding OnboardingFullAgreementText}\"", mainShellAxaml, StringComparison.Ordinal);
        Assert.Contains("FullTermsUrl=\"{Binding OnboardingFullTermsUrl}\"", mainShellAxaml, StringComparison.Ordinal);
        Assert.Contains("InnvtOverlayDragHelper.CreateWindowDragStrip", mainShellCs, StringComparison.Ordinal);
        Assert.Contains("InnvtOverlayDragHelper.AttachBackdropWindowDrag", mainShellCs, StringComparison.Ordinal);

        // 3. Canonical Palma legal URL & structured highlights
        Assert.Equal("https://palma.innvt.in/legal/terms", Palma.Infrastructure.Storage.PalmaOnboardingBackupCoordinator.FullTermsUrl);
        Assert.Equal(4, Palma.Infrastructure.Storage.PalmaOnboardingBackupCoordinator.DefaultTermsHighlights.Count);

        // 4. Zero placeholder template or contradictory "Private & Offline" / "OFFLINE READY · 0 CLOUD" copy in src/
        var forbiddenWave37Copy = new[]
        {
            "Pre-Release Template",
            "Private & Offline",
            "OFFLINE READY · 0 CLOUD",
        };
        var copyViolations = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(appRoot, "src"), "*.*", SearchOption.AllDirectories))
        {
            var ext = Path.GetExtension(file);
            if (ext is ".cs" or ".axaml")
            {
                var content = File.ReadAllText(file);
                foreach (var bad in forbiddenWave37Copy)
                {
                    if (content.Contains(bad, StringComparison.OrdinalIgnoreCase))
                    {
                        copyViolations.Add($"{Path.GetRelativePath(appRoot, file)} contains forbidden Wave 37 copy '{bad}'");
                    }
                }
            }
        }

        Assert.Empty(copyViolations);
    }

    [Fact]
    public void Wave38_And_Wave38_1_LiveBackupMigration_WindowTiling_And_PublicDragHelper_Are_Enforced()
    {
        var appRoot = ResolveAppRoot();
        var mainWindowAxaml = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.Desktop", "MainWindow.axaml"));
        var mainWindowCs = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.Desktop", "MainWindow.axaml.cs"));
        var mainShellAxaml = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.UI", "Views", "MainShellView.axaml"));
        var mainShellCs = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.UI", "Views", "MainShellView.axaml.cs"));
        var viewModelCs = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.UI", "ViewModels", "PalmaShellViewModel.cs"));
        var adapterCs = File.ReadAllText(Path.Combine(appRoot, "src", "Palma.Infrastructure", "Storage", "PalmaBackupSnapshotTransferAdapter.cs"));
        var pinJson = File.ReadAllText(Path.Combine(appRoot, "eng", "FrameworkPin.json"));

        // Wave 38.1: Tiling-safe desktop window defaults (MinWidth <= 480, MinHeight <= 480) via shared InnvtWindowChrome
        Assert.Contains("MinWidth=\"480\"", mainWindowAxaml, StringComparison.Ordinal);
        Assert.Contains("MinHeight=\"480\"", mainWindowAxaml, StringComparison.Ordinal);
        Assert.Contains("InnvtWindowChrome.ApplyDesktopWindowDefaults", mainWindowCs, StringComparison.Ordinal);

        // Wave 38.1: Shared public InnvtOverlayDragHelper adopted; zero duplicate private drag helpers in MainShellView
        Assert.Contains("InnvtOverlayDragHelper.CreateWindowDragStrip", mainShellCs, StringComparison.Ordinal);
        Assert.Contains("InnvtOverlayDragHelper.AttachBackdropWindowDrag", mainShellCs, StringComparison.Ordinal);
        Assert.DoesNotContain("AttachWindowMoveDrag", mainShellCs, StringComparison.Ordinal);
        Assert.DoesNotContain("private static bool IsFromInteractiveDescendant", mainShellCs, StringComparison.Ordinal);

        // Wave 38 Pillar B: Live Settings backup destination switching + SQLCipher DELETE normalization + crash recovery
        Assert.Contains("<fw:InnvtBackupDestinationSettingsView", mainShellAxaml, StringComparison.Ordinal);
        Assert.Contains("IBackupSnapshotTransferAdapter", adapterCs, StringComparison.Ordinal);
        Assert.Contains("IInnvtContractBackupSnapshotTransferAdapter", adapterCs, StringComparison.Ordinal);
        Assert.Contains("PRAGMA journal_mode = DELETE;", adapterCs, StringComparison.Ordinal);
        Assert.Contains("PRAGMA integrity_check(1);", adapterCs, StringComparison.Ordinal);
        Assert.Contains("RecoverInterruptedBackupMigrationAsync", viewModelCs, StringComparison.Ordinal);

        // Framework Wave 38 + 38.1 pin lockstep metadata
        using var pinDoc = JsonDocument.Parse(pinJson);
        Assert.Equal("59d52adb616d3544bdea894c5c1a2620cb8e591f0023890d19fe2a4d0b71ca13", pinDoc.RootElement.GetProperty("frameworkPublicSourceJsonSha256").GetString());
        Assert.Equal(178695, pinDoc.RootElement.GetProperty("frameworkPublicSourceBytes").GetInt32());
        Assert.Equal(920, pinDoc.RootElement.GetProperty("frameworkPublicSourceFileCount").GetInt32());
        Assert.Equal(22, pinDoc.RootElement.GetProperty("frameworkPublicSourceExcludedCount").GetInt32());
    }
}
