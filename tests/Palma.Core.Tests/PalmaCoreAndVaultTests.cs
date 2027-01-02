// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Innvt.Framework.Abstractions.Lifecycle;
using Innvt.Framework.Abstractions.Onboarding;
using Innvt.Framework.Abstractions.Security;
using Innvt.Framework.AI.Abstractions;
using Innvt.Framework.AI.Ava;
using Innvt.Framework.Contracts.Crypto;
using Innvt.Framework.Contracts.Onboarding;
using Innvt.Framework.Contracts.Storage;
using Innvt.Framework.Core.Lifecycle;
using Innvt.Framework.Core.Onboarding;
using Innvt.Framework.Core.Protection;
using Innvt.Framework.Core.Recovery;
using Microsoft.Data.Sqlite;
using Palma.Core.Domain;
using Palma.Core.Services;
using Palma.Infrastructure.AI;
using Palma.Infrastructure.Memory;
using Palma.Infrastructure.Storage;

namespace Palma.Core.Tests;

/// <summary>
/// Phase 3 local-first genealogy, Indian/Global kinship resolution, GEDCOM 7.0 portability,
/// Living-Relative privacy &amp; EXIF scrubbing, MemKernel U &gt; T &gt; A isolation, owned SQLCipher 4.19.0
/// encryption, and offline Ava orchestrator verification tests.
/// </summary>
public sealed class PalmaCoreAndVaultTests
{
    [Fact]
    public void Indian_And_Global_Kinship_Path_Resolver_Computes_Valyachan_Ammamma_Adoptive_And_Equivalents()
    {
        var graph = PalmaSampleFamily.CreateDefaultGraph();
        var resolver = new KinshipPathResolver();

        // Maternal Elder Uncle: Meera -> Lakshmi -> Devaki -> Raghavan (M.B+)
        var uncle = resolver.ResolvePath(graph, PalmaSampleFamily.MeeraId, PalmaSampleFamily.RaghavanId, "ml-IN");
        Assert.Equal("M.B+", uncle.KinshipCode);
        Assert.Equal("വല്യച്ചൻ", uncle.NativeTitle);
        Assert.Equal("Valyachan", uncle.RomanizedTitle);
        Assert.False(uncle.IncludesAdoptiveOrGuardianBond);
        Assert.Equal(4, uncle.Steps.Length);
        Assert.Contains("Mamaji", uncle.RegionalEquivalents["hi-IN"], StringComparison.Ordinal);
        Assert.Contains("Thaimaman", uncle.RegionalEquivalents["ta-IN"], StringComparison.Ordinal);
        Assert.Contains("Mamoon Jaan", uncle.RegionalEquivalents["ur-IN"], StringComparison.Ordinal);

        // Maternal Grandmother: Meera -> Lakshmi -> Devaki (M.M)
        var grandmother = resolver.ResolvePath(graph, PalmaSampleFamily.MeeraId, PalmaSampleFamily.DevakiId, "ml-IN");
        Assert.Equal("M.M", grandmother.KinshipCode);
        Assert.Equal("അമ്മമ്മ", grandmother.NativeTitle);
        Assert.Equal("Ammamma", grandmother.RomanizedTitle);

        // Adoptive Daughter: Meera -> Ananya (D.ADOPT)
        var adoptiveDaughter = resolver.ResolvePath(graph, PalmaSampleFamily.MeeraId, PalmaSampleFamily.AnanyaId, "ml-IN");
        Assert.Equal("D.ADOPT", adoptiveDaughter.KinshipCode);
        Assert.True(adoptiveDaughter.IncludesAdoptiveOrGuardianBond);
        Assert.Equal("Dathuputhri", adoptiveDaughter.RomanizedTitle);

        // Global Pack fallback
        var globalUncle = resolver.ResolvePath(graph, PalmaSampleFamily.MeeraId, PalmaSampleFamily.RaghavanId, "en-US", KinshipPackRegistry.GlobalPackId);
        Assert.Equal("Maternal Uncle", globalUncle.NativeTitle);
    }

    [Fact]
    public void Gedcom7_RoundTrip_Preserves_Palma_Extensions_And_Scrubs_Living_Minors_And_Revoked_Relatives()
    {
        var graph = PalmaSampleFamily.CreateDefaultGraph();

        // 1. Privacy-scrubbed Extended Palma export (DEFAULT ON)
        var scrubbedGed = Gedcom7Serializer.ExportGedcom7(graph, VisibilityCircle.ExtendedFamily, scrubLivingRelatives: true);
        Assert.Contains("2 VERS 7.0", scrubbedGed, StringComparison.Ordinal);
        Assert.Contains("2 TAG _PALMA", scrubbedGed, StringComparison.Ordinal);
        Assert.Contains("2 PEDI ADOPTED", scrubbedGed, StringComparison.Ordinal);

        // Deceased ancestors & consented adults remain intact
        Assert.Contains("Devaki /Amma/", scrubbedGed, StringComparison.Ordinal);
        Assert.Contains("Vadakkedath Ancestral House", scrubbedGed, StringComparison.Ordinal);

        // Living minors (Aarav, Ananya) MUST NOT leak unredacted into Extended export!
        Assert.DoesNotContain("Aarav", scrubbedGed, StringComparison.Ordinal);
        Assert.DoesNotContain("Ananya", scrubbedGed, StringComparison.Ordinal);
        Assert.Contains(FamilyPrivacyGuard.RedactedMinorDisplayName, scrubbedGed, StringComparison.Ordinal);

        // PrivateDraft (Suresh) & ConsentRevoked (Ramesh) MUST be masked and their private contacts stripped!
        Assert.DoesNotContain("Suresh", scrubbedGed, StringComparison.Ordinal);
        Assert.DoesNotContain("Ramesh", scrubbedGed, StringComparison.Ordinal);
        Assert.DoesNotContain("+971-50-PRIVATE", scrubbedGed, StringComparison.Ordinal);
        Assert.DoesNotContain("+91-98-REVOKED", scrubbedGed, StringComparison.Ordinal);
        Assert.Contains(FamilyPrivacyGuard.RedactedAdultDisplayName, scrubbedGed, StringComparison.Ordinal);

        // Meera has HideBirthYear=true -> year 1990 scrubbed, --09-04 retained!
        Assert.DoesNotContain("1990-09-04", scrubbedGed, StringComparison.Ordinal);
        Assert.Contains("2 DATE --09-04", scrubbedGed, StringComparison.Ordinal);

        // 2. Round-trip parse back into FamilyTreeGraph cleanly
        var imported = Gedcom7Serializer.ImportGedcom7(scrubbedGed);
        Assert.Equal(graph.Members.Length, imported.Members.Length);
        Assert.True(imported.Edges.Any(e => e.Kind == KinshipEdgeKind.AdoptiveParent));
        var devaki = imported.Members.First(m => m.MemberId == PalmaSampleFamily.DevakiId);
        Assert.Equal("ദേവകി അമ്മ", devaki.FullNameNative);
        Assert.Equal("Vadakkedath Ancestral House", devaki.AncestralHouse);
        Assert.Equal(FamilyTrustRing.VerifiedVitalRecord, devaki.VitalTrustRing);
    }

    [Fact]
    public void Living_Relative_Privacy_Guard_Strips_Jpeg_Exif_App1_Gps_And_Rejects_Biometric_Face_Embeddings()
    {
        // Construct minimal valid JPEG containing an APP1 (0xFF 0xE1) EXIF GPS payload + SOS + EOI
        var gpsPayload = "Exif\0\0GPS:10.5276N,76.2144E"u8.ToArray();
        var segLen = gpsPayload.Length + 2;
        using var ms = new MemoryStream();
        ms.Write([0xFF, 0xD8]); // SOI
        ms.Write([0xFF, 0xE1, (byte)(segLen >> 8), (byte)(segLen & 0xFF)]); // APP1 EXIF/GPS
        ms.Write(gpsPayload);
        ms.Write([0xFF, 0xDA, 0x00, 0x04, 0x11, 0x22, 0xFF, 0xD9]); // SOS + payload + EOI
        var rawJpeg = ms.ToArray();

        var stripped = FamilyPrivacyGuard.StripJpegExifApp1(rawJpeg);
        Assert.Equal(0xFF, stripped[0]);
        Assert.Equal(0xD8, stripped[1]);
        Assert.Equal(0xFF, stripped[^2]);
        Assert.Equal(0xD9, stripped[^1]);
        var strippedAscii = System.Text.Encoding.ASCII.GetString(stripped);
        Assert.DoesNotContain("10.5276N", strippedAscii, StringComparison.Ordinal);
        Assert.DoesNotContain("Exif", strippedAscii, StringComparison.Ordinal);

        // Verify zero biometric face-recognition enforcement
        var graph = PalmaSampleFamily.CreateDefaultGraph();
        var cleanPhoto = FamilyPrivacyGuard.SanitizePhotoForSharing(graph.Photos[0]);
        Assert.True(cleanPhoto.ExifGpsStripped);
        Assert.False(cleanPhoto.ContainsRawGpsMetadata);

        var forbiddenBiometricPhoto = graph.Photos[0] with { HasBiometricFaceEmbedding = true };
        Assert.Throws<InvalidOperationException>(() => FamilyPrivacyGuard.SanitizePhotoForSharing(forbiddenBiometricPhoto));
    }

    [Fact]
    public async Task MemKernel_U_Over_T_Over_A_Blocks_Oral_Stories_From_Overwriting_Verified_Vitals_Or_Privacy_Locks()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var memKernel = FamilyMemKernelService.CreateDefault();
        await memKernel.SeedFamilyPrivacyLocksAsync("ml-IN", KinshipPackRegistry.IndiaPackId, ct);

        // Lock living minor [U] and verified civil birth registry [T]
        var lockRes = await memKernel.RecordLivingConsentLockAsync(
            PalmaSampleFamily.AaravId, LivingConsentStatus.GuardianApprovedMinor, VisibilityCircle.CloseHousehold, isMinor: true, ct: ct);
        Assert.True(lockRes.Accepted);

        var vitalRes = await memKernel.RecordVerifiedVitalFactAsync(
            "vital.devaki.birth", "Born 1938-05-14 · Thrissur Municipal Archive", "sha256:8c4a...91d2", ct);
        Assert.True(vitalRes.Accepted);

        // Anecdotal oral story [A] attempting to overwrite verified [T] birth year MUST BE DENIED!
        var oralAttackOnVital = await memKernel.RecordOralStoryMemoryAsync(
            "vital.devaki.birth", "Grandmother remembered being born in 1936", "oral-story-monsoon", ct);
        Assert.False(oralAttackOnVital.Accepted);
        Assert.Equal("trust_ring_precedence_denied", oralAttackOnVital.RefusalCode);

        // Anecdotal oral story [A] attempting to weaken [U] living minor guardian lock MUST BE DENIED!
        var oralAttackOnPrivacy = await memKernel.RecordOralStoryMemoryAsync(
            $"family.consent.{PalmaSampleFamily.AaravId}", "status=ConfirmedConsent; circle=ExtendedFamily", "untrusted-sync", ct);
        Assert.False(oralAttackOnPrivacy.Accepted);
        Assert.Equal("trust_ring_precedence_denied", oralAttackOnPrivacy.RefusalCode);

        // Storing the oral story under its own Ring [A] key succeeds & brief segregates [U] / [T] / [A]!
        var storyRes = await memKernel.RecordOralStoryMemoryAsync(
            "story.devaki.monsoon", "Born around 1936 during Thrissur monsoon courtyard evenings", "oral-story-monsoon", ct);
        Assert.True(storyRes.Accepted);

        var brief = await memKernel.BuildFamilyArchivistBriefAsync("Devaki birth Thrissur privacy minor", tokenBudget: 1200, ct: ct);
        Assert.NotEmpty(brief.UserRules);
        Assert.NotEmpty(brief.ToolFacts);
        Assert.NotEmpty(brief.AssistantNotes);
        Assert.Contains("1938-05-14", brief.RenderedBrief, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Live_Native_Rust_Ava_MemKernel_Enforces_U_Over_T_Over_A_With_IsNativeBackendActive_True()
    {
        var ct = TestContext.Current.CancellationToken;
        var loaded = AvaNativeLibraryApi.TryLoadDefault(out var nativeLib, out var loadError, AppContext.BaseDirectory);
        Assert.True(loaded, $"Expected staged libava_mobile_ffi in test output: {loadError}");
        Assert.NotNull(nativeLib);
        Assert.True(nativeLib.HasMemKernelExports, "Staged libava_mobile_ffi must export all 7 ava_memkernel_* symbols.");

        await using var memKernel = FamilyMemKernelService.CreateWithOptionalNative(
            capacityBytes: 256 * 1024,
            stagedBaseDirectory: AppContext.BaseDirectory);

        Assert.True(memKernel.IsNativeBackendActive, "AvaMemKernelStore.CreateWithOptionalNative must activate live native Rust ava_memkernel_* backend.");
        await memKernel.SeedFamilyPrivacyLocksAsync("ml-IN", KinshipPackRegistry.IndiaPackId, ct);

        var minorLock = await memKernel.RecordLivingConsentLockAsync(
            PalmaSampleFamily.AaravId, LivingConsentStatus.GuardianApprovedMinor, VisibilityCircle.CloseHousehold, isMinor: true, ct: ct);
        Assert.True(minorLock.Accepted);

        var verifiedBirth = await memKernel.RecordVerifiedVitalFactAsync(
            "vital.devaki.birth", "1938-05-14 Thrissur Municipal Archive", "sha256:8c4a91d2", ct);
        Assert.True(verifiedBirth.Accepted);

        // Live native Rust U > T > A check: [A] oral memory MUST NOT overwrite [T] verified vital or [U] minor privacy lock!
        var deniedVital = await memKernel.RecordOralStoryMemoryAsync(
            "vital.devaki.birth", "Oral memory estimated 1936", "oral-story-monsoon", ct);
        Assert.False(deniedVital.Accepted);
        Assert.Equal(MemKernelTrustRing.Tool, deniedVital.EffectiveTrustRing);

        var deniedPrivacy = await memKernel.RecordOralStoryMemoryAsync(
            $"family.consent.{PalmaSampleFamily.AaravId}", "status=ConfirmedConsent; circle=ExtendedFamily", "untrusted-sync", ct);
        Assert.False(deniedPrivacy.Accepted);
        Assert.Equal(MemKernelTrustRing.User, deniedPrivacy.EffectiveTrustRing);

        // Distinct [A] story key succeeds and native brief + snapshot succeed cleanly.
        var acceptedStory = await memKernel.RecordOralStoryMemoryAsync(
            "story.devaki.monsoon", "Monsoon courtyard lamp stories from Thrissur", "oral-story-monsoon", ct);
        Assert.True(acceptedStory.Accepted);

        var brief = await memKernel.BuildFamilyArchivistBriefAsync("Devaki Thrissur privacy minor", tokenBudget: 1024, ct: ct);
        Assert.NotEmpty(brief.UserRules);
        Assert.NotEmpty(brief.ToolFacts);
        Assert.NotEmpty(brief.AssistantNotes);

        var snapshot = await memKernel.SnapshotAsync(ct);
        Assert.True(snapshot.UsedBytes > 0);
        Assert.False(string.IsNullOrWhiteSpace(snapshot.PayloadSha256Hex));
    }

    [Fact]
    public async Task SqlCipher_Encrypted_Family_Vault_RoundTrips_Graph_Fts5_And_Rejects_Wrong_Passphrase()
    {
        var ct = TestContext.Current.CancellationToken;
        var tempDir = Path.Combine(Path.GetTempPath(), $"palma-vault-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var dbPath = Path.Combine(tempDir, "palma-family.db");

        try
        {
            var graph = PalmaSampleFamily.CreateDefaultGraph();
            var vault = new PalmaVaultStore(dbPath, "nilavilakku-passphrase-2026");
            await vault.InitializeAsync(ct);

            foreach (var m in graph.Members)
                await vault.UpsertMemberAsync(m, ct);
            foreach (var e in graph.Edges)
                await vault.UpsertEdgeAsync(e, ct);
            foreach (var v in graph.VitalRecords)
                await vault.UpsertVitalRecordAsync(v, ct);
            foreach (var s in graph.OralStories)
                await vault.UpsertOralStoryAsync(s, ct);
            foreach (var g in graph.Gatherings)
                await vault.UpsertGatheringAsync(g, ct);

            var loaded = await vault.LoadFamilyGraphAsync(graph.FamilyTitle, graph.PrimaryAncestralHouse, ct);
            Assert.Equal(graph.Members.Length, loaded.Members.Length);
            Assert.Equal(graph.Edges.Length, loaded.Edges.Length);
            Assert.Equal(graph.VitalRecords.Length, loaded.VitalRecords.Length);
            Assert.Equal(graph.OralStories.Length, loaded.OralStories.Length);
            Assert.Single(loaded.Gatherings);

            // FTS5 search across Indic & English terms
            var ftsHits = await vault.SearchMemoriesAsync("Pradhaman", ct: ct);
            Assert.NotEmpty(ftsHits);

            // Accessibility profile round-trip
            var profile = new PalmaAccessibilityProfile("ur-IN", KinshipPackRegistry.IndiaPackId, true, 1.35, true, false, true);
            await vault.SaveAccessibilityProfileAsync(profile, ct);
            var loadedProfile = await vault.LoadAccessibilityProfileAsync(ct);
            Assert.NotNull(loadedProfile);
            Assert.Equal("ur-IN", loadedProfile.ActiveLanguageCode);
            Assert.True(loadedProfile.ElderModeEnabled);
            Assert.Equal(1.35, loadedProfile.FontScaleMultiplier);

            // Wrong passphrase MUST throw SqliteException (proving real AES-256 SQLCipher encryption at rest!)
            var wrongVault = new PalmaVaultStore(dbPath, "wrong-passphrase");
            await Assert.ThrowsAsync<SqliteException>(() => wrongVault.InitializeAsync(ct));
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task PalmaAvaOrchestrator_Boots_OfflineOnly_With_Zero_Cloud_Egress_And_Respects_Privacy()
    {
        var ct = TestContext.Current.CancellationToken;
        var tempDir = Path.Combine(Path.GetTempPath(), $"palma-ava-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            await using var orchestrator = await PalmaAvaOrchestrator.OpenAsync(tempDir, allowStagedNativeOpen: false, ct: ct);
            var status = await orchestrator.GetRuntimeStatusAsync(ct);
            Assert.True(status.IsOfflineOnlyDefault);
            Assert.Equal(PalmaLanguageTrack.Indic, status.ActiveLanguageTrack);
            Assert.True(status.MemKernelUsedBytes > 0);

            var graph = PalmaSampleFamily.CreateDefaultGraph();
            var answer = await orchestrator.AskFamilyArchivistOfflineAsync("Tell me about Vadakkedath stories", graph, ct: ct);
            Assert.Contains("[U]", answer, StringComparison.Ordinal);
            Assert.Contains("[T]", answer, StringComparison.Ordinal);
            Assert.Contains("[A]", answer, StringComparison.Ordinal);
            Assert.Contains("living minors guardian-locked", answer, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void Gatherings_And_Keepsake_Service_Exports_Ics_ConsentAware_Milestones_And_Rtl_Urdu_Svg_Card()
    {
        var graph = PalmaSampleFamily.CreateDefaultGraph();
        var ics = KeepsakeAndGatheringService.ExportGatheringToIcs(graph.Gatherings[0]);
        Assert.Contains("BEGIN:VCALENDAR", ics, StringComparison.Ordinal);
        Assert.Contains("SUMMARY:Vadakkedath Onam Family Reunion", ics, StringComparison.Ordinal);
        Assert.Contains("END:VCALENDAR", ics, StringComparison.Ordinal);

        var milestones = KeepsakeAndGatheringService.DeriveConsentAwareMilestones(graph, VisibilityCircle.ExtendedFamily);
        Assert.Contains(milestones, m => m.IsMemorial && m.Title.Contains("Devaki Amma", StringComparison.Ordinal));
        Assert.Contains(milestones, m => m.MemberId == PalmaSampleFamily.MeeraId && m.Subtitle.Contains("Birth Year Hidden", StringComparison.Ordinal));
        // Living minors & revoked relatives MUST NOT appear in Extended Palma milestones!
        Assert.DoesNotContain(milestones, m => m.MemberId == PalmaSampleFamily.AaravId);
        Assert.DoesNotContain(milestones, m => m.MemberId == PalmaSampleFamily.RameshId);

        // RTL Urdu Keepsake Card for a living minor scrubs minor's real name cleanly
        var minor = graph.Members.First(m => m.MemberId == PalmaSampleFamily.AaravId);
        var rtlSvg = KeepsakeAndGatheringService.ExportKeepsakeCardSvg(minor, graph.OralStories[0], "ur-IN", isRtl: true);
        Assert.Contains("direction=\"rtl\"", rtlSvg, StringComparison.Ordinal);
        Assert.Contains("پالما", rtlSvg, StringComparison.Ordinal);
        Assert.DoesNotContain("Aarav", rtlSvg, StringComparison.Ordinal);
    }

    [Fact]
    public void Kinship_Pack_Registry_Loads_All_22_Indian_Scheduled_Languages_Plus_English_And_Global_Pack()
    {
        var registry = new KinshipPackRegistry();
        var india = registry.GetIndiaPack();
        var global = registry.GetGlobalPack();

        Assert.Equal(23, india.Languages.Length); // 22 Scheduled Indian Languages + English
        Assert.True(india.Languages.First(l => l.Code == "ur-IN").IsRtl);
        Assert.True(india.Languages.First(l => l.Code == "ks-IN").IsRtl);
        Assert.True(india.Languages.First(l => l.Code == "sd-IN").IsRtl);
        Assert.Equal("global-gedcom7-v1", global.PackId);
    }

    [Fact]
    public async Task Wave31_DesktopShutdownDrainCoordinator_Drains_MemKernel_In_Under_200ms()
    {
        await using var memKernel = FamilyMemKernelService.CreateDefault();
        await memKernel.SeedFamilyPrivacyLocksAsync("ml-IN", KinshipPackRegistry.IndiaPackId, TestContext.Current.CancellationToken);

        var drain = new DesktopShutdownDrainCoordinator();
        Assert.True(drain.DrainBudget <= TimeSpan.FromMilliseconds(150));

        using var reg = drain.RegisterParticipant("palma.core.test.memkernel", _ => memKernel.DisposeAsync());
        var report = await drain.BeginShutdownAsync();

        Assert.Equal(InnvtShutdownPhase.Completed, report.Phase);
        Assert.Equal(AppWorkDrainStatus.Drained, report.DrainStatus);
        Assert.Empty(report.TimedOutParticipants);
        Assert.True(
            report.Elapsed < TimeSpan.FromMilliseconds(200),
            $"Expected non-blocking shutdown drain < 200 ms, got {report.Elapsed.TotalMilliseconds:F1} ms.");
    }

    [Fact]
    public void Cnsa2_Pqc_Family_Backup_RoundTrip_Verifies_Innvtk1_MlKem1024_MlDsa87_And_Preserves_Minor_Scrub()
    {
        var crypto = new BouncyCastlePqcCryptoProvider(preferNativeNet10: true);
        var backupService = new PalmaPqcBackupService(crypto);
        var graph = PalmaSampleFamily.CreateDefaultGraph();

        var (kemPub, kemPriv) = crypto.GenerateMlKem1024KeyPair();
        var (sigPub, sigPriv) = crypto.GenerateSigningKeyPair(InnvtPqcSignatureAlgorithm.MlDsa87);
        using var kemKeyPair = new InnvtPqcKeyPair(kemPub, kemPriv);
        using var sigKeyPair = new InnvtPqcKeyPair(sigPub, sigPriv);

        var archive = backupService.CreateEncryptedBackup(
            graph,
            kemKeyPair.ExportPublicKey(),
            sigKeyPair.ExportPrivateKey(),
            exportAudience: VisibilityCircle.ExtendedFamily,
            scrubLivingRelatives: true);

        Assert.Equal(PalmaPqcBackupService.ArchiveSchema, archive.Schema);
        Assert.Equal("INNVTKE1", archive.EnvelopeFormat);
        Assert.Equal("palma-backup-v1", archive.SignatureContext);
        Assert.True(archive.LivingRelativesScrubbed);

        var rawEnvelope = Convert.FromBase64String(archive.EnvelopeBase64);
        Assert.Equal("INNVTKE1", Encoding.ASCII.GetString(rawEnvelope, 0, 8));
        var rawSignature = Convert.FromBase64String(archive.SignatureBase64);
        Assert.Equal(InnvtPqcConstants.MlDsa87SignatureBytes, rawSignature.Length);

        // Serialized archive MUST NOT leak plaintext GEDCOM records or living minor names.
        var json = PalmaPqcBackupService.SerializeArchive(archive);
        Assert.DoesNotContain("0 HEAD", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Devaki", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Aarav", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Ananya", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Suresh", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Ramesh", json, StringComparison.Ordinal);

        // Round-trip deserialize + verify ML-DSA-87 + decrypt INNVTKE1 envelope
        var reloaded = PalmaPqcBackupService.DeserializeArchive(json);
        var opened = backupService.TryOpenAndVerifyBackup(
            reloaded,
            kemKeyPair.ExportPrivateKey(),
            sigKeyPair.ExportPublicKey(),
            out var restoredGraph,
            out var restoredGedcom,
            out var failureReason);

        Assert.True(opened, $"Expected valid CNSA 2.0 backup to open, failed with: {failureReason}");
        Assert.Equal(string.Empty, failureReason);
        Assert.NotNull(restoredGraph);
        Assert.NotNull(restoredGedcom);
        Assert.Equal(graph.Members.Length, restoredGraph!.Members.Length);

        // Deceased ancestor intact; living minors & revoked/private-draft adults strictly scrubbed!
        Assert.Contains("Devaki /Amma/", restoredGedcom!, StringComparison.Ordinal);
        Assert.DoesNotContain("Aarav", restoredGedcom!, StringComparison.Ordinal);
        Assert.DoesNotContain("Ananya", restoredGedcom!, StringComparison.Ordinal);
        Assert.DoesNotContain("Suresh", restoredGedcom!, StringComparison.Ordinal);
        Assert.DoesNotContain("Ramesh", restoredGedcom!, StringComparison.Ordinal);
        Assert.Contains(FamilyPrivacyGuard.RedactedMinorDisplayName, restoredGedcom!, StringComparison.Ordinal);
        Assert.Contains(FamilyPrivacyGuard.RedactedAdultDisplayName, restoredGedcom!, StringComparison.Ordinal);
    }

    [Fact]
    public void Cnsa2_Pqc_Family_Backup_Rejects_Ciphertext_Metadata_Signature_And_WrongKey_Tampering()
    {
        var crypto = new BouncyCastlePqcCryptoProvider(preferNativeNet10: true);
        var backupService = new PalmaPqcBackupService(crypto);
        var graph = PalmaSampleFamily.CreateDefaultGraph();

        var (kemPub, kemPriv) = crypto.GenerateMlKem1024KeyPair();
        var (otherKemPub, otherKemPriv) = crypto.GenerateMlKem1024KeyPair();
        var (sigPub, sigPriv) = crypto.GenerateSigningKeyPair(InnvtPqcSignatureAlgorithm.MlDsa87);
        var (otherSigPub, otherSigPriv) = crypto.GenerateSigningKeyPair(InnvtPqcSignatureAlgorithm.MlDsa87);
        using var kemKeyPair = new InnvtPqcKeyPair(kemPub, kemPriv);
        using var otherKemKeyPair = new InnvtPqcKeyPair(otherKemPub, otherKemPriv);
        using var sigKeyPair = new InnvtPqcKeyPair(sigPub, sigPriv);
        using var otherSigKeyPair = new InnvtPqcKeyPair(otherSigPub, otherSigPriv);

        var archive = backupService.CreateEncryptedBackup(
            graph,
            kemKeyPair.ExportPublicKey(),
            sigKeyPair.ExportPrivateKey());

        // 1. Tamper single bit inside INNVTKE1 ciphertext payload
        var tamperedEnvBytes = Convert.FromBase64String(archive.EnvelopeBase64);
        tamperedEnvBytes[^1] ^= 0x01;
        var tamperedCiphertextArchive = archive with { EnvelopeBase64 = Convert.ToBase64String(tamperedEnvBytes) };
        Assert.False(backupService.TryOpenAndVerifyBackup(
            tamperedCiphertextArchive, kemKeyPair.ExportPrivateKey(), sigKeyPair.ExportPublicKey(), out _, out _, out var ctReason));
        Assert.Equal("ciphertext_sha512_mismatch", ctReason);

        // 2. Tamper ciphertext AND recompute SHA-512 -> ML-DSA-87 signature MUST still reject!
        var recomputedSha = Convert.ToHexStringLower(crypto.HashSha512(tamperedEnvBytes));
        var forgedDigestArchive = tamperedCiphertextArchive with { CiphertextSha512Hex = recomputedSha };
        Assert.False(backupService.TryOpenAndVerifyBackup(
            forgedDigestArchive, kemKeyPair.ExportPrivateKey(), sigKeyPair.ExportPublicKey(), out _, out _, out var forgedSigReason));
        Assert.Equal("mldsa87_signature_invalid", forgedSigReason);

        // 3. Tamper ML-DSA-87 signature byte
        var tamperedSigBytes = Convert.FromBase64String(archive.SignatureBase64);
        tamperedSigBytes[0] ^= 0x80;
        var tamperedSigArchive = archive with { SignatureBase64 = Convert.ToBase64String(tamperedSigBytes) };
        Assert.False(backupService.TryOpenAndVerifyBackup(
            tamperedSigArchive, kemKeyPair.ExportPrivateKey(), sigKeyPair.ExportPublicKey(), out _, out _, out var sigReason));
        Assert.Equal("mldsa87_signature_invalid", sigReason);

        // 4. Tamper authenticated metadata (FamilyTitle / LivingRelativesScrubbed / SignatureContext)
        var tamperedTitleArchive = archive with { FamilyTitle = "Tampered Lineage" };
        Assert.False(backupService.TryOpenAndVerifyBackup(
            tamperedTitleArchive, kemKeyPair.ExportPrivateKey(), sigKeyPair.ExportPublicKey(), out _, out _, out var metaReason));
        Assert.Equal("mldsa87_signature_invalid", metaReason);

        var tamperedContextArchive = archive with { SignatureContext = "wrong-context-v1" };
        Assert.False(backupService.TryOpenAndVerifyBackup(
            tamperedContextArchive, kemKeyPair.ExportPrivateKey(), sigKeyPair.ExportPublicKey(), out _, out _, out var ctxReason));
        Assert.Equal("signature_context_mismatch", ctxReason);

        // 5. Wrong ML-DSA-87 signer public key
        Assert.False(backupService.TryOpenAndVerifyBackup(
            archive, kemKeyPair.ExportPrivateKey(), otherSigKeyPair.ExportPublicKey(), out _, out _, out var wrongSignerReason));
        Assert.Equal("mldsa87_signature_invalid", wrongSignerReason);

        // 6. Wrong ML-KEM-1024 recipient private key (signature passes, INNVTKE1 AES-GCM open fails!)
        Assert.False(backupService.TryOpenAndVerifyBackup(
            archive, otherKemKeyPair.ExportPrivateKey(), sigKeyPair.ExportPublicKey(), out _, out _, out var wrongKeyReason));
        Assert.Equal("innvtke1_envelope_open_failed", wrongKeyReason);
    }

    private sealed class MockBackupEnvironmentProbe(string homeRoot, IReadOnlySet<string> existingDirectories) : IInnvtBackupEnvironmentProbe
    {
        public bool IsMacOS => true;
        public bool IsWindows => false;
        public string? UserProfilePath => homeRoot;
        public string? GetEnvironmentVariable(string variableName) => null;
        public bool DirectoryExists(string path) => existingDirectories.Contains(path);
        public IEnumerable<string> EnumerateDirectories(string directoryPath, string searchPattern)
        {
            var prefix = searchPattern.TrimEnd('*');
            return existingDirectories
                .Where(d => string.Equals(Path.GetDirectoryName(d), directoryPath, StringComparison.Ordinal)
                    && Path.GetFileName(d).StartsWith(prefix, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Wave33_Onboarding_StartupGate_Is_Persistent_On_FirstRun_Shows_WhatsNew_Once_And_Detects_Backup_Locations()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"palma-wave33-gate-{Guid.NewGuid():N}");
        var stateDir = Path.Combine(tempRoot, "state");
        var localVaultRoot = Path.Combine(tempRoot, "vault");
        var fakeHome = Path.Combine(tempRoot, "home");
        var fakeICloud = Path.Combine(fakeHome, "Library", "Mobile Documents", "com~apple~CloudDocs");
        var fakeCloudStorage = Path.Combine(fakeHome, "Library", "CloudStorage");
        var fakeGoogleDrive = Path.Combine(fakeCloudStorage, "GoogleDrive-family");
        var fakeGoogleMyDrive = Path.Combine(fakeGoogleDrive, "My Drive");
        var fakeOneDrive = Path.Combine(fakeCloudStorage, "OneDrive-Personal");

        var probe = new MockBackupEnvironmentProbe(
            fakeHome,
            new HashSet<string>(StringComparer.Ordinal)
            {
                fakeICloud,
                fakeCloudStorage,
                fakeGoogleDrive,
                fakeGoogleMyDrive,
                fakeOneDrive,
            });

        try
        {
            // 1. Fresh launch -> FirstTimeOnboarding (persistent across cold restarts, NEVER auto-dismisses!)
            var firstLaunch = PalmaOnboardingBackupCoordinator.CreateForDirectory(stateDir, localVaultRoot, probe);
            Assert.Equal(InnvtStartupRouteDecision.FirstTimeOnboarding, firstLaunch.EvaluateStartupRoute("0.1.0"));

            var secondColdLaunchWithoutCompletion = PalmaOnboardingBackupCoordinator.CreateForDirectory(stateDir, localVaultRoot, probe);
            Assert.Equal(InnvtStartupRouteDecision.FirstTimeOnboarding, secondColdLaunchWithoutCompletion.EvaluateStartupRoute("0.1.0"));

            // 2. All 6 WhatsApp-style backup choices surfaced; Innvt One Cloud Sync is Coming Soon & non-persistable
            var locations = firstLaunch.DetectBackupLocations();
            Assert.Equal(6, locations.Count);
            Assert.True(locations.Single(l => l.Provider == InnvtBackupProvider.LocalOnly).IsDetected);
            Assert.True(locations.Single(l => l.Provider == InnvtBackupProvider.AppleICloudDrive).IsDetected);
            Assert.True(locations.Single(l => l.Provider == InnvtBackupProvider.GoogleDrive).IsDetected);
            Assert.True(locations.Single(l => l.Provider == InnvtBackupProvider.OneDrive).IsDetected);
            Assert.True(locations.Single(l => l.Provider == InnvtBackupProvider.CustomFolder).IsDetected);
            var innvtOne = locations.Single(l => l.Provider == InnvtBackupProvider.InnvtOneFuture);
            Assert.True(innvtOne.IsComingSoon);
            Assert.False(innvtOne.IsDetected);

            Assert.Throws<ArgumentException>(() =>
                firstLaunch.CompleteOnboarding(InnvtBackupProvider.InnvtOneFuture, null, InnvtBackupCadence.Daily, "0.1.0"));

            // 3. Complete onboarding -> WorkspaceReady on subsequent restarts
            var completed = firstLaunch.CompleteOnboarding(
                InnvtBackupProvider.AppleICloudDrive,
                customFolderPath: null,
                InnvtBackupCadence.Weekly,
                currentAppVersion: "0.1.0");
            Assert.True(completed.OnboardingCompleted);
            Assert.Equal(PalmaOnboardingBackupCoordinator.CurrentTermsVersion, completed.TermsAcceptedVersion);
            Assert.Equal(InnvtBackupProvider.AppleICloudDrive, completed.BackupProvider);
            Assert.Equal(InnvtBackupCadence.Weekly, completed.BackupCadence);

            var returningLaunch = PalmaOnboardingBackupCoordinator.CreateForDirectory(stateDir, localVaultRoot, probe);
            Assert.Equal(InnvtStartupRouteDecision.WorkspaceReady, returningLaunch.EvaluateStartupRoute("0.1.0"));
            Assert.Equal(InnvtBackupProvider.AppleICloudDrive, returningLaunch.CurrentState.BackupProvider);

            // 4. Version bump -> WhatsNewUpdate shown ONCE, then WorkspaceReady thereafter
            Assert.Equal(InnvtStartupRouteDecision.WhatsNewUpdate, returningLaunch.EvaluateStartupRoute("0.2.0"));
            returningLaunch.MarkWhatsNewSeen("0.2.0");

            var afterWhatsNewLaunch = PalmaOnboardingBackupCoordinator.CreateForDirectory(stateDir, localVaultRoot, probe);
            Assert.Equal(InnvtStartupRouteDecision.WorkspaceReady, afterWhatsNewLaunch.EvaluateStartupRoute("0.2.0"));
            Assert.Equal("0.2.0", afterWhatsNewLaunch.CurrentState.LastSeenAppVersion);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void Wave33_Backup_Destination_Wires_To_Cnsa2_Innvtk1_Pqc_Archive_And_Manifest_RoundTrip()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"palma-wave33-backup-{Guid.NewGuid():N}");
        var stateDir = Path.Combine(tempRoot, "state");
        var localVaultRoot = Path.Combine(tempRoot, "vault");
        var customDriveRoot = Path.Combine(tempRoot, "external-ssd");
        Directory.CreateDirectory(customDriveRoot);

        try
        {
            var crypto = new BouncyCastlePqcCryptoProvider(preferNativeNet10: true);
            var (kemPub, kemPriv) = crypto.GenerateMlKem1024KeyPair();
            var (sigPub, sigPriv) = crypto.GenerateSigningKeyPair(InnvtPqcSignatureAlgorithm.MlDsa87);
            using var kemKeyPair = new InnvtPqcKeyPair(kemPub, kemPriv);
            using var sigKeyPair = new InnvtPqcKeyPair(sigPub, sigPriv);

            var coordinator = PalmaOnboardingBackupCoordinator.CreateForDirectory(
                stateDir,
                localVaultRoot,
                pqcBackupService: new PalmaPqcBackupService(crypto));
            coordinator.CompleteOnboarding(
                InnvtBackupProvider.CustomFolder,
                customDriveRoot,
                InnvtBackupCadence.Weekly,
                "0.1.0");

            var graph = PalmaSampleFamily.CreateDefaultGraph();
            var writeResult = coordinator.WriteEncryptedPqcBackup(
                graph,
                kemKeyPair.ExportPublicKey(),
                sigKeyPair.ExportPrivateKey(),
                exportAudience: VisibilityCircle.ExtendedFamily,
                scrubLivingRelatives: true);

            Assert.False(writeResult.FellBackToLocalDevice);
            Assert.Equal(InnvtBackupProvider.CustomFolder, writeResult.Provider);
            Assert.Equal(InnvtBackupCadence.Weekly, writeResult.Cadence);
            Assert.StartsWith(customDriveRoot, writeResult.BackupDirectory, StringComparison.Ordinal);
            Assert.True(File.Exists(writeResult.ArchiveFilePath));
            Assert.True(File.Exists(writeResult.ManifestFilePath));

            var verified = coordinator.TryVerifyAndOpenBackupFromDirectory(
                writeResult.BackupDirectory,
                kemKeyPair.ExportPrivateKey(),
                sigKeyPair.ExportPublicKey(),
                out var manifest,
                out var restoredGraph,
                out var restoredGedcom,
                out var failureReason);

            Assert.True(verified, $"Expected persisted CNSA 2.0 backup to verify cleanly, failed with: {failureReason}");
            Assert.NotNull(manifest);
            Assert.Equal("com.palma.app", manifest!.ApplicationId);
            Assert.Equal(InnvtBackupProvider.CustomFolder, manifest.Provider);
            Assert.True(manifest.EncryptedAtRest);
            Assert.NotNull(restoredGraph);
            Assert.Equal(graph.Members.Length, restoredGraph!.Members.Length);
            Assert.Contains("Devaki /Amma/", restoredGedcom!, StringComparison.Ordinal);
            Assert.DoesNotContain("Aarav", restoredGedcom!, StringComparison.Ordinal);
            Assert.DoesNotContain("Ananya", restoredGedcom!, StringComparison.Ordinal);
            Assert.Contains(FamilyPrivacyGuard.RedactedMinorDisplayName, restoredGedcom!, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void Wave34_ResetForFreshStart_And_Legacy_Terms_Guard_Work_Across_LocalSource_And_OpenSource_Contracts()
    {
        // 1. Pure OpenSource policy check (Palma.Core)
        Assert.True(PalmaOnboardingTermsPolicy.RequiresInitialTermsAcceptance(null));
        Assert.True(PalmaOnboardingTermsPolicy.RequiresInitialTermsAcceptance("   "));
        Assert.True(PalmaOnboardingTermsPolicy.RequiresInitialTermsAcceptance("legacy-2026"));
        Assert.True(PalmaOnboardingTermsPolicy.RequiresInitialTermsAcceptance("LEGACY-v0"));
        Assert.False(PalmaOnboardingTermsPolicy.RequiresInitialTermsAcceptance(PalmaOnboardingTermsPolicy.CurrentTermsVersion));

        var tempRoot = Path.Combine(Path.GetTempPath(), $"palma-wave34-reset-{Guid.NewGuid():N}");
        var stateDir = Path.Combine(tempRoot, "state");
        var localVaultRoot = Path.Combine(tempRoot, "vault");
        var ossStateDir = Path.Combine(tempRoot, "oss-state");

        try
        {
            // 2. LocalSource (InnvtOnboardingGate + PalmaOnboardingBackupCoordinator)
            Directory.CreateDirectory(stateDir);
            Directory.CreateDirectory(localVaultRoot);
            var store = new InnvtOnboardingStateStore(stateDir);
            store.Save(new InnvtOnboardingState
            {
                SchemaVersion = InnvtOnboardingState.CurrentSchemaVersion,
                OnboardingCompleted = true,
                TermsAcceptedVersion = "legacy-2026-pre-wave33",
                LastSeenAppVersion = "0.1.0",
                BackupProvider = InnvtBackupProvider.LocalOnly,
                BackupCadence = InnvtBackupCadence.Daily,
            });

            // Legacy terms version MUST NEVER silently bypass Wave 33 visual onboarding
            var legacyCoordinator = PalmaOnboardingBackupCoordinator.CreateForDirectory(stateDir, localVaultRoot);
            Assert.Equal(InnvtStartupRouteDecision.FirstTimeOnboarding, legacyCoordinator.EvaluateStartupRoute("0.1.0"));

            // Complete onboarding properly, then verify ResetForFreshStart leaves zero garbage directories
            legacyCoordinator.CompleteOnboarding(InnvtBackupProvider.LocalOnly, null, InnvtBackupCadence.Daily, "0.1.0");
            Assert.Equal(InnvtStartupRouteDecision.WorkspaceReady, legacyCoordinator.EvaluateStartupRoute("0.1.0"));

            var resetState = legacyCoordinator.ResetForFreshStart();
            Assert.False(resetState.OnboardingCompleted);
            Assert.Equal(InnvtStartupRouteDecision.FirstTimeOnboarding, legacyCoordinator.EvaluateStartupRoute("0.1.0"));
            Assert.False(Directory.Exists(Path.Combine(localVaultRoot, "recovery-archives")));

            // Re-opening from disk MUST deterministically route to FirstTimeOnboarding
            var afterResetCoordinator = PalmaOnboardingBackupCoordinator.CreateForDirectory(stateDir, localVaultRoot);
            Assert.Equal(InnvtStartupRouteDecision.FirstTimeOnboarding, afterResetCoordinator.EvaluateStartupRoute("0.1.0"));

            // 3. OpenSource Contract (Innvt.Framework.Contracts.Onboarding.InnvtContractOnboardingGate)
            var ossStore = new FileInnvtContractOnboardingStore(ossStateDir);
            ossStore.Save(new InnvtContractOnboardingState(
                HasCompletedOnboarding: true,
                AcceptedTermsVersion: "legacy-pre-wave33",
                LastSeenAppVersion: "0.1.0",
                SelectedBackupProvider: InnvtContractBackupProvider.LocalOnly,
                BackupCadence: InnvtContractBackupCadence.Daily,
                CustomBackupDirectory: null,
                UpdatedAtUtc: DateTimeOffset.UtcNow));

            var ossGate = new InnvtContractOnboardingGate(ossStore);
            Assert.True(InnvtContractOnboardingGate.RequiresInitialTermsAcceptance("legacy-pre-wave33"));
            Assert.Equal(InnvtContractStartupRoute.FirstTimeOnboarding, ossGate.EvaluateStartupRoute("0.1.0", hasWhatsNewContent: true));

            ossStore.Save(new InnvtContractOnboardingState(
                HasCompletedOnboarding: true,
                AcceptedTermsVersion: PalmaOnboardingTermsPolicy.CurrentTermsVersion,
                LastSeenAppVersion: "0.1.0",
                SelectedBackupProvider: InnvtContractBackupProvider.LocalOnly,
                BackupCadence: InnvtContractBackupCadence.Daily,
                CustomBackupDirectory: null,
                UpdatedAtUtc: DateTimeOffset.UtcNow));
            Assert.Equal(InnvtContractStartupRoute.WorkspaceReady, ossGate.EvaluateStartupRoute("0.1.0", hasWhatsNewContent: true));

            ossGate.ResetForFreshStart();
            Assert.Null(ossStore.TryLoad());
            Assert.Equal(InnvtContractStartupRoute.FirstTimeOnboarding, ossGate.EvaluateStartupRoute("0.1.0", hasWhatsNewContent: true));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    private sealed class FailingTestMigration(int targetVersion, string name) : IInnvtDatabaseMigration
    {
        public int TargetVersion => targetVersion;
        public string Name => name;
        public string Description => "Intentional failure step verifying zero-loss snapshot restore.";
        public string ChecksumSha384 => InnvtSqlMigration.ComputeSha384Hex(targetVersion, name, "FAIL");

        public async ValueTask ApplyAsync(DbConnection connection, DbTransaction transaction, CancellationToken cancellationToken)
        {
            await using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = "CREATE TABLE IF NOT EXISTS doomed_temp_table (id INTEGER PRIMARY KEY);";
            await cmd.ExecuteNonQueryAsync(cancellationToken);
            throw new InvalidOperationException("Simulated mid-migration write failure.");
        }
    }

    private sealed class FailingContractTestMigration(int targetVersion, string name) : IInnvtContractDatabaseMigration
    {
        public int TargetVersion => targetVersion;
        public string Name => name;
        public string Description => "Intentional OpenSource contract failure step verifying snapshot restore.";
        public string ChecksumSha384 => InnvtContractSqlMigration.ComputeSha384Hex(targetVersion, name, "FAIL");

        public async ValueTask ApplyAsync(DbConnection connection, DbTransaction transaction, CancellationToken cancellationToken)
        {
            await using var cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = "CREATE TABLE IF NOT EXISTS doomed_oss_table (id INTEGER PRIMARY KEY);";
            await cmd.ExecuteNonQueryAsync(cancellationToken);
            throw new InvalidOperationException("Simulated OpenSource migration failure.");
        }
    }

    private sealed class MockTeamIdKeychainProvider : ICustodyTransferMasterKeyProvider
    {
        private byte[]? _storedKey;

        public InnvtSecureStorageCustodyMode CustodyMode => InnvtSecureStorageCustodyMode.MacOsDataProtectionKeychain;

        public MasterKeyOutcome TryReadMasterKey(InnvtAppIdentity identity, string accountName) =>
            _storedKey is null
                ? MasterKeyOutcome.NotFound(CustodyMode)
                : MasterKeyOutcome.Success(_storedKey, CustodyMode);

        public MasterKeyOutcome GetOrCreateMasterKey(InnvtAppIdentity identity, string accountName)
        {
            if (_storedKey is null)
            {
                _storedKey = RandomNumberGenerator.GetBytes(MasterKeyOutcome.ExpectedMasterKeyBytes);
            }

            return MasterKeyOutcome.Success(_storedKey, CustodyMode);
        }

        public MasterKeyOutcome TryStoreExistingMasterKey(
            InnvtAppIdentity identity,
            string accountName,
            ReadOnlySpan<byte> existingKeyBytes32)
        {
            _storedKey = existingKeyBytes32.ToArray();
            return MasterKeyOutcome.Success(_storedKey, CustodyMode);
        }

        public bool TryDeleteMasterKey(
            InnvtAppIdentity identity,
            string accountName,
            out MasterKeyCustodyStatus status,
            out int osStatus)
        {
            osStatus = 0;
            if (_storedKey is null)
            {
                status = MasterKeyCustodyStatus.NotFound;
                return false;
            }

            CryptographicOperations.ZeroMemory(_storedKey);
            _storedKey = null;
            status = MasterKeyCustodyStatus.Success;
            return true;
        }
    }

    [Fact]
    public async Task Wave35_SqlCipher_ZeroLoss_Migrations_Snapshot_Retention_Rollback_Restore_And_Downgrade_Protection()
    {
        var ct = TestContext.Current.CancellationToken;
        var tempRoot = Path.Combine(Path.GetTempPath(), $"palma-wave35-mig-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        var dbPath = Path.Combine(tempRoot, "palma-family.db");
        var legacyDbPath = Path.Combine(tempRoot, "legacy-palma.db");

        try
        {
            // 1. Fresh encrypted SQLCipher vault -> automatic v0 -> v2 migration with Wave 36 zero-garbage cleanup!
            var vault = new PalmaVaultStore(dbPath, "wave35-nilavilakku-passphrase");
            await vault.InitializeAsync(ct);

            Assert.NotNull(vault.LastMigrationReport);
            Assert.Equal(InnvtMigrationOutcome.Migrated, vault.LastMigrationReport!.Outcome);
            Assert.Equal(0, vault.LastMigrationReport.InitialSchemaVersion);
            Assert.Equal(PalmaVaultStore.CurrentSchemaVersion, vault.LastMigrationReport.FinalSchemaVersion);
            Assert.Equal([1, 2], vault.LastMigrationReport.AppliedVersions);
            Assert.True(vault.LastMigrationReport.IntegrityCheckPassed);
            // Wave 36 DeleteTemporarySnapshotAfterVerifiedSuccess=true: ZERO leftover snapshot files or empty directory!
            Assert.Null(vault.LastMigrationReport.PreMigrationSnapshotPath);
            Assert.False(string.IsNullOrWhiteSpace(vault.LastMigrationReport.PreMigrationSnapshotSha384));
            Assert.False(Directory.Exists(vault.SnapshotDirectory));

            // Seed real family data into the encrypted v2 database
            var graph = PalmaSampleFamily.CreateDefaultGraph();
            await vault.UpsertMemberAsync(graph.Members[0], ct);
            await vault.UpsertOralStoryAsync(graph.OralStories[0], ct);

            // 2. Mid-migration failure on v3 -> automatic zero-loss rollback & restore of encrypted snapshot
            var withFailingV3 = PalmaVaultStore.CreateCanonicalMigrations()
                .Concat([new FailingTestMigration(3, "palma_failing_v3")])
                .ToArray();
            var failureReport = await vault.MigrateAsync(withFailingV3, ct: ct);

            Assert.Equal(InnvtMigrationOutcome.RestoredPreMigrationSnapshotAfterFailure, failureReport.Outcome);
            Assert.True(failureReport.RestoredFromSnapshot);
            Assert.True(failureReport.IntegrityCheckPassed);
            Assert.Equal(2, failureReport.FinalSchemaVersion);

            // Verify zero data loss after automatic snapshot restore
            var reopenedAfterFailure = new PalmaVaultStore(dbPath, "wave35-nilavilakku-passphrase");
            var restoredGraph = await reopenedAfterFailure.LoadFamilyGraphAsync(graph.FamilyTitle, graph.PrimaryAncestralHouse, ct);
            Assert.Single(restoredGraph.Members);
            Assert.Equal(graph.Members[0].MemberId, restoredGraph.Members[0].MemberId);
            Assert.Single(restoredGraph.OralStories);

            // 3. Opt-in rolling snapshot retention (when DeleteTemporarySnapshotAfterVerifiedSuccess=false, keeps <= 3)
            var rollingSteps = new List<IInnvtDatabaseMigration>(PalmaVaultStore.CreateCanonicalMigrations());
            for (var ver = 3; ver <= 6; ver++)
            {
                rollingSteps.Add(new InnvtSqlMigration(
                    ver,
                    $"palma_step_v{ver}",
                    $"Additive step v{ver}",
                    $"CREATE TABLE IF NOT EXISTS palma_ext_v{ver} (id INTEGER PRIMARY KEY);"));
                var stepReport = await reopenedAfterFailure.MigrateAsync(
                    rollingSteps,
                    maxRetainedSnapshots: 3,
                    deleteTemporarySnapshotAfterVerifiedSuccess: false,
                    ct: ct);
                Assert.Equal(InnvtMigrationOutcome.Migrated, stepReport.Outcome);
                Assert.Equal(ver, stepReport.FinalSchemaVersion);
            }

            var retainedManifests = Directory.GetFiles(reopenedAfterFailure.SnapshotDirectory, "palma-family.db.pre-v*.sha384.json");
            Assert.True(retainedManifests.Length <= 3, $"Expected <= 3 retained snapshot manifests, found {retainedManifests.Length}.");
            Assert.Equal(3, retainedManifests.Length);

            // 4. Downgrade protection: older app (max v2) opening v6 DB MUST refuse without touching data
            var olderClientVault = new PalmaVaultStore(dbPath, "wave35-nilavilakku-passphrase");
            var downgradeEx = await Assert.ThrowsAsync<PalmaVaultMigrationException>(() => olderClientVault.InitializeAsync(ct));
            Assert.Equal(InnvtMigrationOutcome.DowngradeDetected, downgradeEx.Report.Outcome);
            Assert.Equal(6, downgradeEx.Report.InitialSchemaVersion);

            var downgradeDescriptor = PalmaOnboardingBackupCoordinator.BuildRecoveryDescriptorForMigrationReport(
                downgradeEx.Report,
                discoveredBackup: null);
            Assert.Equal(InnvtStartupRecoveryReason.DowngradeRequired, downgradeDescriptor.Reason);
            Assert.False(downgradeDescriptor.CanRetry);
            Assert.False(downgradeDescriptor.CanRestoreFromBackup);

            // 5. Legacy pre-Wave-35 Palma vault upgrade (family_members exists, user_version == 0, no ledger)
            PalmaSqlCipherRuntime.EnsureInitialized();
            var legacyKeyHex = Convert.ToHexStringLower(PalmaVaultStore.DeriveVaultKeyBytes("legacy-passphrase-2026"));
            await using (var legacyConn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = legacyDbPath, Pooling = false }.ToString()))
            {
                await legacyConn.OpenAsync(ct);
                await using (var keyCmd = legacyConn.CreateCommand())
                {
                    keyCmd.CommandText = $"PRAGMA key = \"x'{legacyKeyHex}'\"; PRAGMA cipher_memory_security = ON;";
                    await keyCmd.ExecuteNonQueryAsync(ct);
                }

                await using (var initCmd = legacyConn.CreateCommand())
                {
                    initCmd.CommandText = ((InnvtSqlMigration)PalmaVaultStore.CreateCanonicalMigrations()[0]).SqlScript;
                    await initCmd.ExecuteNonQueryAsync(ct);
                }

                await using (var seedCmd = legacyConn.CreateCommand())
                {
                    seedCmd.CommandText = """
                        INSERT INTO family_members (member_id, full_name_latin, ancestral_house, is_living, consent_status, payload_json)
                        VALUES ('legacy-devaki', 'Devaki Amma', 'Vadakkedath', 0, 1, $json);
                        """;
                    seedCmd.Parameters.AddWithValue("$json", System.Text.Json.JsonSerializer.Serialize(graph.Members[0], new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
                    await seedCmd.ExecuteNonQueryAsync(ct);
                }
            }

            var upgradedLegacyVault = new PalmaVaultStore(legacyDbPath, "legacy-passphrase-2026");
            await upgradedLegacyVault.InitializeAsync(ct);
            Assert.Equal(InnvtMigrationOutcome.Migrated, upgradedLegacyVault.LastMigrationReport!.Outcome);
            Assert.Equal(1, upgradedLegacyVault.LastMigrationReport.InitialSchemaVersion);
            Assert.Equal(2, upgradedLegacyVault.LastMigrationReport.FinalSchemaVersion);
            Assert.Equal([2], upgradedLegacyVault.LastMigrationReport.AppliedVersions);
            var legacyGraph = await upgradedLegacyVault.LoadFamilyGraphAsync(graph.FamilyTitle, graph.PrimaryAncestralHouse, ct);
            Assert.Single(legacyGraph.Members);
            Assert.Equal(graph.Members[0].FullNameLatin, legacyGraph.Members[0].FullNameLatin);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task Wave35_SqlCipher_RekeyCoordinator_And_OpenSource_Contract_Migration_Parity()
    {
        var ct = TestContext.Current.CancellationToken;
        var tempRoot = Path.Combine(Path.GetTempPath(), $"palma-wave35-rekey-oss-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        var dbPath = Path.Combine(tempRoot, "rekey-family.db");
        var ossDbPath = Path.Combine(tempRoot, "oss-contract-family.db");

        try
        {
            // 1. LocalSource PalmaVaultStore snapshot-protected SQLCipher PRAGMA rekey
            var graph = PalmaSampleFamily.CreateDefaultGraph();
            var vault = new PalmaVaultStore(dbPath, "initial-passphrase-v1");
            await vault.InitializeAsync(ct);
            await vault.UpsertMemberAsync(graph.Members[0], ct);

            var rekeyReport = await vault.RekeyAsync("rotated-passphrase-v2", ct);
            Assert.True(rekeyReport.IntegrityCheckPassed);
            // Wave 36 zero-garbage cleanup: temporary pre-rekey snapshot & empty directory deleted after verified success!
            Assert.Null(rekeyReport.PreMigrationSnapshotPath);
            Assert.False(Directory.Exists(vault.SnapshotDirectory));

            // Old passphrase MUST fail; new passphrase opens intact encrypted records!
            var oldKeyVault = new PalmaVaultStore(dbPath, "initial-passphrase-v1");
            await Assert.ThrowsAsync<SqliteException>(() => oldKeyVault.InitializeAsync(ct));

            var rotatedVault = new PalmaVaultStore(dbPath, "rotated-passphrase-v2");
            var loaded = await rotatedVault.LoadFamilyGraphAsync(graph.FamilyTitle, graph.PrimaryAncestralHouse, ct);
            Assert.Single(loaded.Members);
            Assert.Equal(graph.Members[0].MemberId, loaded.Members[0].MemberId);

            // 2. OpenSource Contract Parity (InnvtContractDatabaseMigrationRunner + InnvtContractDatabaseRekeyCoordinator)
            PalmaSqlCipherRuntime.EnsureInitialized();
            var ossKey1 = PalmaVaultStore.DeriveVaultKeyBytes("oss-contract-pass-1");
            var ossKey2 = PalmaVaultStore.DeriveVaultKeyBytes("oss-contract-pass-2");
            var activeOssHex = Convert.ToHexStringLower(ossKey1);

            await using var ossConn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = ossDbPath, Pooling = false }.ToString());
            ossConn.StateChange += (_, args) =>
            {
                if (args.CurrentState == ConnectionState.Open)
                {
                    using var keyCmd = ossConn.CreateCommand();
                    keyCmd.CommandText = $"PRAGMA key = \"x'{activeOssHex}'\"; PRAGMA cipher_memory_security = ON;";
                    keyCmd.ExecuteNonQuery();
                }
            };
            await ossConn.OpenAsync(ct);

            var ossOptions = new InnvtContractDatabaseMigrationOptions
            {
                ApplicationId = "com.palma.app",
                CurrentAppVersion = "0.1.0",
                DatabaseFilePath = ossDbPath,
                MaxRetainedSnapshots = 3,
                RequireIntegrityCheckBeforeAndAfter = true,
                PrepareDatabaseFileReplacementAsync = static _ =>
                {
                    SqliteConnection.ClearAllPools();
                    return ValueTask.CompletedTask;
                },
            };

            var ossSteps = new IInnvtContractDatabaseMigration[]
            {
                new InnvtContractSqlMigration(1, "oss_core_v1", "Core table", "CREATE TABLE IF NOT EXISTS oss_notes (id TEXT PRIMARY KEY, body TEXT NOT NULL);"),
                new InnvtContractSqlMigration(2, "oss_seed_v2", "Seed note", "INSERT INTO oss_notes (id, body) VALUES ('n1', 'Heritage safe');"),
            };
            var ossRunner = new InnvtContractDatabaseMigrationRunner();
            var ossMigrateReport = await ossRunner.MigrateAsync(ossConn, ossOptions, ossSteps, ct);
            Assert.Equal(InnvtContractMigrationOutcome.Migrated, ossMigrateReport.Outcome);
            Assert.Equal([1, 2], ossMigrateReport.AppliedVersions);
            Assert.True(ossMigrateReport.IntegrityCheckPassed);
            // Wave 36 OpenSource contract parity: zero leftover temporary snapshots after verified success!
            Assert.Null(ossMigrateReport.PreMigrationSnapshotPath);
            Assert.False(Directory.Exists(Path.Combine(tempRoot, InnvtContractDatabaseMigrationSnapshotGuard.DefaultSnapshotFolderName)));

            // OpenSource rollback on failing v3 preserves n1 intact
            var ossFailReport = await ossRunner.MigrateAsync(
                ossConn,
                ossOptions,
                ossSteps.Concat([new FailingContractTestMigration(3, "oss_fail_v3")]),
                ct);
            Assert.Equal(InnvtContractMigrationOutcome.RestoredPreMigrationSnapshotAfterFailure, ossFailReport.Outcome);
            Assert.True(ossFailReport.RestoredFromSnapshot);

            // OpenSource contract downgrade detection (older v1 runner vs v2 DB)
            var ossDowngradeReport = await ossRunner.MigrateAsync(ossConn, ossOptions, [ossSteps[0]], ct);
            Assert.Equal(InnvtContractMigrationOutcome.DowngradeDetected, ossDowngradeReport.Outcome);

            // OpenSource contract rekey
            var ossRekeySql = InnvtContractDatabaseRekeyCoordinator.FormatSqlCipherHexRekeySql(ossKey2);
            var ossRekeyReport = await InnvtContractDatabaseRekeyCoordinator.RekeyWithSnapshotProtectionAsync(
                ossConn,
                ossOptions,
                async (conn, innerCt) =>
                {
                    await using var cmd = conn.CreateCommand();
                    cmd.CommandText = ossRekeySql;
                    await cmd.ExecuteNonQueryAsync(innerCt);
                },
                ct);
            Assert.True(ossRekeyReport.IntegrityCheckPassed);
            activeOssHex = Convert.ToHexStringLower(ossKey2);

            await ossConn.CloseAsync();
            await ossConn.OpenAsync(ct);
            await using var verifyCmd = ossConn.CreateCommand();
            verifyCmd.CommandText = "SELECT body FROM oss_notes WHERE id = 'n1';";
            Assert.Equal("Heritage safe", await verifyCmd.ExecuteScalarAsync(ct) as string);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task Wave35_CustodyUpgradeMasterKeyProvider_Transfers_Local0600_Key_And_Preserves_Vault_Continuity()
    {
        var ct = TestContext.Current.CancellationToken;
        var tempRoot = Path.Combine(Path.GetTempPath(), $"palma-wave35-custody-{Guid.NewGuid():N}");
        var vaultDir = Path.Combine(tempRoot, "vault");
        Directory.CreateDirectory(vaultDir);
        var dbPath = Path.Combine(vaultDir, "palma-family.db");

        try
        {
            var identity = PalmaOnboardingBackupCoordinator.CanonicalBackupIdentity;
            const string accountName = "palma-master-kek-v1";
            var graph = PalmaSampleFamily.CreateDefaultGraph();

            // 1. Ad-hoc signed macOS phase: Local0600MasterKeyProvider creates and stores Master KEK
            var adHocProvider = PalmaVaultStore.CreateMasterKeyProviderWithCustodyUpgrade(vaultDir, primaryOsProvider: null);
            Assert.Equal(InnvtSecureStorageCustodyMode.MacOsAdHocLocal0600, adHocProvider.CustodyMode);

            var originalKey = new byte[MasterKeyOutcome.ExpectedMasterKeyBytes];
            using (var created = adHocProvider.GetOrCreateMasterKey(identity, accountName))
            {
                Assert.True(created.IsSucceeded);
                created.CopyKeyTo(originalKey);
            }

            var legacyKeyFile = Path.Combine(vaultDir, "local-kek.v1.bin");
            Assert.True(File.Exists(legacyKeyFile));

            // Encrypt SQLCipher family vault with the ad-hoc local Master KEK
            var adHocVault = PalmaVaultStore.FromMasterKey(dbPath, originalKey);
            await adHocVault.InitializeAsync(ct);
            await adHocVault.UpsertMemberAsync(graph.Members[0], ct);

            // 2. Team-ID Developer ID signed update: CustodyUpgradeMasterKeyProvider promotes key seamlessly!
            var teamIdKeychain = new MockTeamIdKeychainProvider();
            var upgradedProvider = PalmaVaultStore.CreateMasterKeyProviderWithCustodyUpgrade(vaultDir, teamIdKeychain);
            Assert.Equal(InnvtSecureStorageCustodyMode.MacOsDataProtectionKeychain, upgradedProvider.CustodyMode);

            var promotedKey = new byte[MasterKeyOutcome.ExpectedMasterKeyBytes];
            using (var promoted = upgradedProvider.TryReadMasterKey(identity, accountName))
            {
                Assert.True(promoted.IsSucceeded);
                Assert.Equal(InnvtSecureStorageCustodyMode.MacOsDataProtectionKeychain, promoted.CustodyMode);
                promoted.CopyKeyTo(promotedKey);
            }

            // Byte-for-byte continuity verified, marker written, legacy 0600 file securely deleted!
            Assert.True(CryptographicOperations.FixedTimeEquals(originalKey, promotedKey));
            Assert.True(File.Exists(Path.Combine(vaultDir, CustodyUpgradeMasterKeyProvider.UpgradeMarkerFileName)));
            Assert.False(File.Exists(legacyKeyFile));

            // Existing encrypted SQLCipher family vault opens transparently with zero data loss!
            var postUpgradeVault = PalmaVaultStore.FromMasterKey(dbPath, promotedKey);
            var loaded = await postUpgradeVault.LoadFamilyGraphAsync(graph.FamilyTitle, graph.PrimaryAncestralHouse, ct);
            Assert.Single(loaded.Members);
            Assert.Equal(graph.Members[0].FullNameLatin, loaded.Members[0].FullNameLatin);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    private sealed class ConstrainedFreeSpaceProbe(long reportedFreeBytes) : IBackupDestinationProbe
    {
        public string NormalizeCanonicalPath(string path) => FileSystemBackupDestinationProbe.Instance.NormalizeCanonicalPath(path);

        public async Task<InnvtBackupDestinationProbeResult> ProbeWriteAccessAsync(string targetDirectory, CancellationToken cancellationToken)
        {
            var real = await FileSystemBackupDestinationProbe.Instance.ProbeWriteAccessAsync(targetDirectory, cancellationToken);
            return real with { AvailableFreeBytes = reportedFreeBytes };
        }

        public Task<IReadOnlyList<string>> DetectUnhydratedCloudStubsAsync(string directory, CancellationToken cancellationToken) =>
            FileSystemBackupDestinationProbe.Instance.DetectUnhydratedCloudStubsAsync(directory, cancellationToken);

        public long? TryGetAvailableFreeSpaceBytes(string targetDirectory) => reportedFreeBytes;
    }

    [Fact]
    public async Task Wave38_Live_Backup_Destination_Migration_EndToEnd_WalNormalization_Conflicts_Guards_And_CrashRecovery()
    {
        var ct = TestContext.Current.CancellationToken;
        var tempRoot = Path.Combine(Path.GetTempPath(), $"palma-wave38-mig-{Guid.NewGuid():N}");
        var customA = Path.Combine(tempRoot, "custom-drive-a");
        var customB = Path.Combine(tempRoot, "custom-drive-b");
        var conflictFolder = Path.Combine(tempRoot, "existing-cloud-backup");
        Directory.CreateDirectory(customA);
        Directory.CreateDirectory(customB);
        Directory.CreateDirectory(conflictFolder);

        const string passphrase = "wave38-palma-nilavilakku-key";
        var keyBytes = PalmaVaultStore.DeriveVaultKeyBytes(passphrase);
        var keyHex = Convert.ToHexStringLower(keyBytes);
        var keyFingerprint = PalmaSqlCipherBackupEngine.ComputeKeyFingerprintSha256(keyBytes);

        try
        {
            // 1. Live app coordinator keeps live vault (vault/) strictly disjoint from local backup root (local-backups/)
            var appCoord = PalmaOnboardingBackupCoordinator.CreateForLiveApp(tempRoot);
            Assert.NotEqual(appCoord.LiveVaultDirectory, appCoord.LocalBackupRoot);
            Assert.False(appCoord.LocalBackupRoot.StartsWith(appCoord.LiveVaultDirectory + Path.DirectorySeparatorChar, StringComparison.Ordinal));
            Assert.False(appCoord.LiveVaultDirectory.StartsWith(appCoord.LocalBackupRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal));
            appCoord.CompleteOnboarding(InnvtBackupProvider.LocalOnly, null, InnvtBackupCadence.Daily, "0.1.0");

            // Seed real encrypted SQLCipher live DB in WAL mode so we prove WAL -> DELETE normalization!
            var liveDbPath = Path.Combine(appCoord.LiveVaultDirectory, PalmaSqlCipherBackupEngine.VaultDatabaseFileName);
            var graph = PalmaSampleFamily.CreateDefaultGraph();
            var liveVault = new PalmaVaultStore(liveDbPath, passphrase);
            await liveVault.InitializeAsync(ct);
            await liveVault.UpsertMemberAsync(graph.Members[0], ct);
            await liveVault.UpsertOralStoryAsync(graph.OralStories[0], ct);

            await using (var walConn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = liveDbPath, Pooling = false }.ToString()))
            {
                await walConn.OpenAsync(ct);
                await using (var keyCmd = walConn.CreateCommand())
                {
                    keyCmd.CommandText = $"PRAGMA key = \"x'{keyHex}'\"; PRAGMA cipher_memory_security = ON;";
                    await keyCmd.ExecuteNonQueryAsync(ct);
                }

                await using var walCmd = walConn.CreateCommand();
                walCmd.CommandText = "PRAGMA journal_mode = WAL;";
                var liveMode = (await walCmd.ExecuteScalarAsync(ct) as string)?.Trim();
                Assert.Equal("wal", liveMode, ignoreCase: true);
            }

            // 2. Immediate backup ("Back up now") into LocalOnly produces verified WAL-free snapshot
            var immediateResult = await appCoord.RunImmediateEncryptedBackupAsync(
                seedGraphSupplier: () => graph,
                explicitPassphrase: passphrase,
                cancellationToken: ct);
            Assert.Equal(InnvtBackupMigrationStatus.Succeeded, immediateResult.Status);
            Assert.NotNull(immediateResult.CommittedManifest);
            var localBackupsDir = appCoord.ResolveBackupDirectory(InnvtBackupProvider.LocalOnly);
            Assert.True(File.Exists(Path.Combine(localBackupsDir, PalmaSqlCipherBackupEngine.VaultDatabaseFileName)));
            Assert.True(File.Exists(Path.Combine(localBackupsDir, InnvtBackupArchiveManifest.FileName)));

            // 3. Live switch LocalOnly -> CustomA (Move / RemoveAfterVerifiedCommit)
            var adapter = appCoord.CreateSnapshotTransferAdapter(seedGraphSupplier: () => graph, explicitPassphrase: passphrase);
            using var migCoord = appCoord.CreateDestinationMigrationCoordinator(adapter: adapter);

            var moveToCustomAReq = appCoord.BuildBackupMigrationRequest(
                InnvtBackupProvider.CustomFolder,
                customA,
                InnvtBackupCadence.Weekly,
                InnvtBackupOldDestinationDisposition.RemoveAfterVerifiedCommit,
                keyFingerprint);
            var moveToAResult = await migCoord.MigrateAsync(moveToCustomAReq, cancellationToken: ct);
            Assert.Equal(InnvtBackupMigrationStatus.Succeeded, moveToAResult.Status);
            Assert.Equal(InnvtBackupProvider.CustomFolder, appCoord.CurrentState.BackupProvider);
            Assert.Equal(customA, appCoord.CurrentState.BackupCustomPath);
            Assert.Equal(InnvtBackupCadence.Weekly, appCoord.CurrentState.BackupCadence);

            // Verify target DB has journal_mode=DELETE, zero -wal/-shm sidecars, zero staging dirs, and passes integrity_check!
            var targetADir = appCoord.ResolveBackupDirectory(InnvtBackupProvider.CustomFolder, customA);
            var targetADb = Path.Combine(targetADir, PalmaSqlCipherBackupEngine.VaultDatabaseFileName);
            Assert.True(File.Exists(targetADb));
            Assert.False(File.Exists(targetADb + "-wal"));
            Assert.False(File.Exists(targetADb + "-shm"));
            Assert.Empty(Directory.EnumerateDirectories(targetADir, ".innvt-migration-*"));

            await using (var roConn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = targetADb, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
            {
                await roConn.OpenAsync(ct);
                await using var keyCmd = roConn.CreateCommand();
                keyCmd.CommandText = $"PRAGMA key = \"x'{keyHex}'\"; PRAGMA cipher_memory_security = ON;";
                await keyCmd.ExecuteNonQueryAsync(ct);
                await using var modeCmd = roConn.CreateCommand();
                modeCmd.CommandText = "PRAGMA journal_mode;";
                Assert.Equal("delete", (await modeCmd.ExecuteScalarAsync(ct) as string)?.Trim(), ignoreCase: true);
                await using var checkCmd = roConn.CreateCommand();
                checkCmd.CommandText = "PRAGMA integrity_check(1);";
                Assert.Equal("ok", (await checkCmd.ExecuteScalarAsync(ct) as string)?.Trim(), ignoreCase: true);
            }

            // Old local backup artifacts removed after verified commit while live vault remains 100% untouched!
            Assert.False(File.Exists(Path.Combine(localBackupsDir, PalmaSqlCipherBackupEngine.VaultDatabaseFileName)));
            Assert.True(File.Exists(liveDbPath));

            // 4. Switch CustomA -> CustomB with KeepOldCopy retains CustomA backup
            var keepToBReq = appCoord.BuildBackupMigrationRequest(
                InnvtBackupProvider.CustomFolder,
                customB,
                InnvtBackupCadence.Daily,
                InnvtBackupOldDestinationDisposition.KeepOldCopy,
                keyFingerprint);
            var keepToBResult = await migCoord.MigrateAsync(keepToBReq, cancellationToken: ct);
            Assert.Equal(InnvtBackupMigrationStatus.Succeeded, keepToBResult.Status);
            Assert.True(File.Exists(targetADb), "KeepOldCopy must retain previous backup artifact.");
            var targetBDir = appCoord.ResolveBackupDirectory(InnvtBackupProvider.CustomFolder, customB);
            Assert.True(File.Exists(Path.Combine(targetBDir, PalmaSqlCipherBackupEngine.VaultDatabaseFileName)));

            // 5. Switch CustomB -> LocalOnly (Move) works cleanly back to local device!
            var backToLocalReq = appCoord.BuildBackupMigrationRequest(
                InnvtBackupProvider.LocalOnly,
                null,
                InnvtBackupCadence.Manual,
                InnvtBackupOldDestinationDisposition.RemoveAfterVerifiedCommit,
                keyFingerprint);
            var backToLocalResult = await migCoord.MigrateAsync(backToLocalReq, cancellationToken: ct);
            Assert.Equal(InnvtBackupMigrationStatus.Succeeded, backToLocalResult.Status);
            Assert.Equal(InnvtBackupProvider.LocalOnly, appCoord.CurrentState.BackupProvider);
            Assert.False(File.Exists(Path.Combine(targetBDir, PalmaSqlCipherBackupEngine.VaultDatabaseFileName)));
            Assert.True(File.Exists(Path.Combine(localBackupsDir, PalmaSqlCipherBackupEngine.VaultDatabaseFileName)));

            // 6. 3-Way Target Conflict Resolution (Prompt -> Cancel -> RestoreFromExistingTarget -> OverwriteTargetWithCurrent)
            // Prepare conflictFolder with a verified backup containing 2 members (graph.Members[0] + graph.Members[1])
            await liveVault.UpsertMemberAsync(graph.Members[1], ct);
            var seedConflictReq = appCoord.BuildBackupMigrationRequest(
                InnvtBackupProvider.CustomFolder,
                conflictFolder,
                InnvtBackupCadence.Daily,
                InnvtBackupOldDestinationDisposition.KeepOldCopy,
                keyFingerprint);
            Assert.Equal(InnvtBackupMigrationStatus.Succeeded, (await migCoord.MigrateAsync(seedConflictReq, cancellationToken: ct)).Status);

            // Switch back to LocalOnly with KeepOldCopy (overwriting the earlier local copy) so conflictFolder retains its 2-member verified backup
            var returnLocalKeep = appCoord.BuildBackupMigrationRequest(
                InnvtBackupProvider.LocalOnly,
                null,
                InnvtBackupCadence.Daily,
                InnvtBackupOldDestinationDisposition.KeepOldCopy,
                keyFingerprint,
                conflictResolution: InnvtBackupTargetConflictResolution.OverwriteTargetWithCurrent);
            Assert.Equal(InnvtBackupMigrationStatus.Succeeded, (await migCoord.MigrateAsync(returnLocalKeep, cancellationToken: ct)).Status);

            // Mutate live vault to have 3 members, then try switching to conflictFolder with Prompt
            await liveVault.UpsertMemberAsync(graph.Members[2], ct);
            var conflictPromptReq = appCoord.BuildBackupMigrationRequest(
                InnvtBackupProvider.CustomFolder,
                conflictFolder,
                InnvtBackupCadence.Weekly,
                InnvtBackupOldDestinationDisposition.KeepOldCopy,
                keyFingerprint,
                conflictResolution: InnvtBackupTargetConflictResolution.Prompt);
            var promptResult = await migCoord.MigrateAsync(conflictPromptReq, cancellationToken: ct);
            Assert.Equal(InnvtBackupMigrationStatus.TargetBackupConflict, promptResult.Status);
            Assert.NotNull(promptResult.Conflict);
            Assert.True(promptResult.Conflict!.HasManifest);
            Assert.True(promptResult.Conflict.IsVerifiedIntact);
            Assert.True(promptResult.Conflict.KeyFingerprintMatches);
            Assert.Equal(InnvtBackupProvider.LocalOnly, appCoord.CurrentState.BackupProvider);

            // 6a. Cancel keeps original active endpoint & 3-member live vault untouched
            var cancelResult = await migCoord.MigrateAsync(
                conflictPromptReq with { ConflictResolution = InnvtBackupTargetConflictResolution.Cancel },
                cancellationToken: ct);
            Assert.Equal(InnvtBackupMigrationStatus.Cancelled, cancelResult.Status);
            Assert.Equal(InnvtBackupProvider.LocalOnly, appCoord.CurrentState.BackupProvider);
            Assert.Equal(3, (await new PalmaVaultStore(liveDbPath, passphrase).LoadFamilyGraphAsync(graph.FamilyTitle, graph.PrimaryAncestralHouse, ct)).Members.Length);

            // 6b. RestoreFromExistingTarget restores 2-member verified backup into live vault & switches endpoint
            var restoreResult = await migCoord.MigrateAsync(
                conflictPromptReq with { ConflictResolution = InnvtBackupTargetConflictResolution.RestoreFromExistingTarget },
                cancellationToken: ct);
            Assert.Equal(InnvtBackupMigrationStatus.Succeeded, restoreResult.Status);
            Assert.Equal(InnvtBackupProvider.CustomFolder, appCoord.CurrentState.BackupProvider);
            Assert.Equal(2, (await new PalmaVaultStore(liveDbPath, passphrase).LoadFamilyGraphAsync(graph.FamilyTitle, graph.PrimaryAncestralHouse, ct)).Members.Length);

            // 6c. Add member[3], switch back to LocalOnly, then OverwriteTargetWithCurrent replaces conflictFolder cleanly
            await new PalmaVaultStore(liveDbPath, passphrase).UpsertMemberAsync(graph.Members[3], ct);
            Assert.Equal(
                InnvtBackupMigrationStatus.Succeeded,
                (await migCoord.MigrateAsync(
                    appCoord.BuildBackupMigrationRequest(
                        InnvtBackupProvider.LocalOnly, null, InnvtBackupCadence.Daily,
                        InnvtBackupOldDestinationDisposition.KeepOldCopy, keyFingerprint,
                        InnvtBackupTargetConflictResolution.OverwriteTargetWithCurrent),
                    cancellationToken: ct)).Status);
            var overwriteReq = appCoord.BuildBackupMigrationRequest(
                InnvtBackupProvider.CustomFolder,
                conflictFolder,
                InnvtBackupCadence.Daily,
                InnvtBackupOldDestinationDisposition.KeepOldCopy,
                keyFingerprint,
                conflictResolution: InnvtBackupTargetConflictResolution.OverwriteTargetWithCurrent);
            var overwriteResult = await migCoord.MigrateAsync(overwriteReq, cancellationToken: ct);
            Assert.Equal(InnvtBackupMigrationStatus.Succeeded, overwriteResult.Status);

            // 7. Safety Guards: invalid nested/live-vault path, insufficient free space, .icloud unhydrated stub, key mismatch
            var nestedLiveTarget = Path.Combine(appCoord.LiveVaultDirectory, "nested-backup");
            var nestedReq = appCoord.BuildBackupMigrationRequest(
                InnvtBackupProvider.CustomFolder, nestedLiveTarget, InnvtBackupCadence.Daily,
                InnvtBackupOldDestinationDisposition.KeepOldCopy, keyFingerprint);
            var nestedResult = await migCoord.MigrateAsync(nestedReq, cancellationToken: ct);
            Assert.Equal(InnvtBackupMigrationStatus.InvalidNestedOrLiveVaultPath, nestedResult.Status);

            using (var lowSpaceCoord = appCoord.CreateDestinationMigrationCoordinator(
                       adapter: adapter,
                       probe: new ConstrainedFreeSpaceProbe(reportedFreeBytes: 1024)))
            {
                var lowSpaceDir = Path.Combine(tempRoot, "tiny-usb");
                Directory.CreateDirectory(lowSpaceDir);
                var lowSpaceReq = appCoord.BuildBackupMigrationRequest(
                    InnvtBackupProvider.CustomFolder, lowSpaceDir, InnvtBackupCadence.Daily,
                    InnvtBackupOldDestinationDisposition.KeepOldCopy, keyFingerprint);
                var lowSpaceResult = await lowSpaceCoord.MigrateAsync(lowSpaceReq, cancellationToken: ct);
                Assert.Equal(InnvtBackupMigrationStatus.InsufficientSpace, lowSpaceResult.Status);
                Assert.NotNull(lowSpaceResult.RequiredBytes);
                Assert.Equal(1024L, lowSpaceResult.AvailableBytes);
            }

            // Unhydrated .icloud placeholder in active source folder MUST refuse switch
            var conflictResolvedDir = appCoord.ResolveBackupDirectory(InnvtBackupProvider.CustomFolder, conflictFolder);
            var icloudStubPath = Path.Combine(conflictResolvedDir, ".palma-family.db.icloud");
            await File.WriteAllTextAsync(icloudStubPath, "icloud-stub", ct);
            var stubBlockedDir = Path.Combine(tempRoot, "post-stub-dest");
            Directory.CreateDirectory(stubBlockedDir);
            var stubResult = await migCoord.MigrateAsync(
                appCoord.BuildBackupMigrationRequest(
                    InnvtBackupProvider.CustomFolder, stubBlockedDir, InnvtBackupCadence.Daily,
                    InnvtBackupOldDestinationDisposition.KeepOldCopy, keyFingerprint),
                cancellationToken: ct);
            Assert.Equal(InnvtBackupMigrationStatus.SourceCloudFilesNotDownloaded, stubResult.Status);
            Assert.NotEmpty(stubResult.UnhydratedCloudFiles);
            File.Delete(icloudStubPath);

            // Key-fingerprint mismatch on RestoreFromExistingTarget MUST fail closed
            var wrongKeyAdapter = PalmaBackupSnapshotTransferAdapter.FromPassphrase("different-family-passphrase");
            using (var wrongKeyCoord = appCoord.CreateDestinationMigrationCoordinator(adapter: wrongKeyAdapter))
            {
                var wrongKeyReq = appCoord.BuildBackupMigrationRequest(
                    InnvtBackupProvider.CustomFolder,
                    customA,
                    InnvtBackupCadence.Daily,
                    InnvtBackupOldDestinationDisposition.KeepOldCopy,
                    wrongKeyAdapter.ComputeActiveKeyFingerprintSha256(),
                    conflictResolution: InnvtBackupTargetConflictResolution.RestoreFromExistingTarget);
                var wrongKeyResult = await wrongKeyCoord.MigrateAsync(wrongKeyReq, cancellationToken: ct);
                Assert.Equal(InnvtBackupMigrationStatus.KeyFingerprintMismatch, wrongKeyResult.Status);
            }

            // 8. Interrupted Crash Recovery cleans orphaned staging + restores aside dir + clears journal
            var crashTarget = Path.Combine(tempRoot, "crash-target");
            var orphanStaging = Path.Combine(crashTarget, ".innvt-migration-staging-crashed");
            var orphanAside = Path.Combine(crashTarget, ".innvt-migration-prev-crashed");
            Directory.CreateDirectory(orphanStaging);
            Directory.CreateDirectory(orphanAside);
            await File.WriteAllTextAsync(Path.Combine(orphanStaging, "partial.db"), "partial", ct);
            await File.WriteAllTextAsync(Path.Combine(orphanAside, "kept-original.dat"), "original-intact", ct);

            var journalStore = new FileBackupMigrationJournalStore(appCoord.MigrationJournalDirectory);
            await journalStore.SaveAsync(new InnvtBackupMigrationJournalEntry
            {
                MigrationId = "crash-sim-01",
                Stage = InnvtBackupMigrationStage.Staged,
                Source = new InnvtBackupEndpoint(InnvtBackupProvider.CustomFolder, conflictResolvedDir, InnvtBackupCadence.Daily, conflictFolder),
                Target = new InnvtBackupEndpoint(InnvtBackupProvider.CustomFolder, crashTarget, InnvtBackupCadence.Daily, crashTarget),
                StagingDirectoryPath = orphanStaging,
                BackupAsideDirectoryPath = orphanAside,
                Disposition = InnvtBackupOldDestinationDisposition.RemoveAfterVerifiedCommit,
                UpdatedUtc = DateTimeOffset.UtcNow,
            }, ct);

            var recoveryReport = await appCoord.RecoverInterruptedBackupMigrationAsync(cancellationToken: ct);
            Assert.Equal(InnvtBackupMigrationStatus.Succeeded, recoveryReport.Status);
            Assert.True(recoveryReport.FoundInterruptedMigration);
            Assert.Equal(InnvtBackupMigrationStage.Staged, recoveryReport.InterruptedStage);
            Assert.True(recoveryReport.CleanedStagingDirectoriesCount >= 2);
            Assert.False(Directory.Exists(orphanStaging));
            Assert.False(Directory.Exists(orphanAside));
            Assert.True(File.Exists(Path.Combine(crashTarget, "kept-original.dat")));
            Assert.Null(await journalStore.LoadAsync(ct));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(keyBytes);
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task Wave38_OpenSource_Contract_BackupDestinationMigrationCoordinator_Parity()
    {
        var ct = TestContext.Current.CancellationToken;
        var tempRoot = Path.Combine(Path.GetTempPath(), $"palma-wave38-oss-{Guid.NewGuid():N}");
        var liveVaultDir = Path.Combine(tempRoot, "vault");
        var sourceDir = Path.Combine(tempRoot, "local-backups", "Backups");
        var targetDir = Path.Combine(tempRoot, "custom-oss-dest", "Backups");
        Directory.CreateDirectory(liveVaultDir);
        Directory.CreateDirectory(sourceDir);
        Directory.CreateDirectory(targetDir);

        const string ossPassphrase = "wave38-oss-contract-passphrase";
        try
        {
            var graph = PalmaSampleFamily.CreateDefaultGraph();
            var dbPath = Path.Combine(liveVaultDir, PalmaSqlCipherBackupEngine.VaultDatabaseFileName);
            var vault = new PalmaVaultStore(dbPath, ossPassphrase);
            await vault.InitializeAsync(ct);
            await vault.UpsertMemberAsync(graph.Members[0], ct);

            var adapter = PalmaContractBackupSnapshotTransferAdapter.FromPassphrase(ossPassphrase, () => graph);
            var keyFp = adapter.ComputeActiveKeyFingerprintSha256();
            var journal = new FileContractBackupMigrationJournalStore(Path.Combine(tempRoot, "state"), "oss-backup-migration-journal.v1.json");
            using var coordinator = new InnvtContractBackupDestinationMigrationCoordinator(
                adapter,
                journal,
                FileSystemContractBackupDestinationProbe.Instance);

            InnvtContractBackupEndpoint? committedEndpoint = null;
            var request = new InnvtContractBackupMigrationRequest
            {
                AppId = PalmaOnboardingBackupCoordinator.CanonicalBackupIdentity.ApplicationId,
                AppVersion = PalmaOnboardingBackupCoordinator.CurrentAppVersion,
                DatabaseSchemaVersion = PalmaVaultStore.CurrentSchemaVersion,
                KeyFingerprintSha256 = keyFp,
                LiveVaultDirectory = liveVaultDir,
                Source = new InnvtContractBackupEndpoint(InnvtContractBackupProvider.LocalOnly, sourceDir, InnvtContractBackupCadence.Daily),
                Target = new InnvtContractBackupEndpoint(InnvtContractBackupProvider.CustomFolder, targetDir, InnvtContractBackupCadence.Weekly, targetDir),
                OldDisposition = InnvtContractBackupOldDestinationDisposition.KeepOldCopy,
                CommitPreferenceAsync = (ep, _) =>
                {
                    committedEndpoint = ep;
                    return Task.CompletedTask;
                },
            };

            var result = await coordinator.MigrateAsync(request, cancellationToken: ct);
            Assert.Equal(InnvtContractBackupMigrationStatus.Succeeded, result.Status);
            Assert.NotNull(committedEndpoint);
            Assert.Equal(InnvtContractBackupProvider.CustomFolder, committedEndpoint!.Provider);
            Assert.True(File.Exists(Path.Combine(targetDir, PalmaSqlCipherBackupEngine.VaultDatabaseFileName)));
            Assert.True(File.Exists(Path.Combine(targetDir, InnvtContractBackupArchiveManifest.FileName)));
            Assert.False(File.Exists(Path.Combine(targetDir, PalmaSqlCipherBackupEngine.VaultDatabaseFileName + "-wal")));

            // Conflict prompt detected on second write into occupied targetDir
            var conflictReq = request with
            {
                Source = new InnvtContractBackupEndpoint(InnvtContractBackupProvider.LocalOnly, sourceDir, InnvtContractBackupCadence.Daily),
                Target = new InnvtContractBackupEndpoint(InnvtContractBackupProvider.CustomFolder, targetDir, InnvtContractBackupCadence.Weekly, targetDir),
                ConflictResolution = InnvtContractBackupTargetConflictResolution.Prompt,
            };
            var conflictResult = await coordinator.MigrateAsync(conflictReq, cancellationToken: ct);
            Assert.Equal(InnvtContractBackupMigrationStatus.TargetBackupConflict, conflictResult.Status);
            Assert.NotNull(conflictResult.Conflict);
            Assert.True(conflictResult.Conflict!.IsVerifiedIntact);
            Assert.True(conflictResult.Conflict.KeyFingerprintMatches);

            // Recovery pass with persisted interrupted journal cleans orphaned staging cleanly
            var orphan = Path.Combine(targetDir, ".innvt-migration-staging-oss-orphan");
            Directory.CreateDirectory(orphan);
            await journal.SaveAsync(new InnvtContractBackupMigrationJournalEntry
            {
                MigrationId = "oss-crash-01",
                Stage = InnvtContractBackupMigrationStage.Staged,
                Source = new InnvtContractBackupEndpoint(InnvtContractBackupProvider.LocalOnly, sourceDir, InnvtContractBackupCadence.Daily),
                Target = new InnvtContractBackupEndpoint(InnvtContractBackupProvider.CustomFolder, targetDir, InnvtContractBackupCadence.Weekly, targetDir),
                StagingDirectoryPath = orphan,
                Disposition = InnvtContractBackupOldDestinationDisposition.KeepOldCopy,
                UpdatedUtc = DateTimeOffset.UtcNow,
            }, ct);
            var recovery = await coordinator.RecoverInterruptedMigrationAsync(ct);
            Assert.Equal(InnvtContractBackupMigrationStatus.Succeeded, recovery.Status);
            Assert.True(recovery.FoundInterruptedMigration);
            Assert.True(recovery.CleanedStagingDirectoriesCount >= 1);
            Assert.False(Directory.Exists(orphan));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }
}
