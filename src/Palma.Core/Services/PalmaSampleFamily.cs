// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using System.Collections.Immutable;
using Palma.Core.Domain;

namespace Palma.Core.Services;

/// <summary>
/// Canonical Vadakkedath &amp; Kizhakkedath multi-generational demo dataset mirroring Figma D01–D07,
/// M01–M02, T01, and S01–S03 cleanly (100% offline local-first sample vault).
/// </summary>
public static class PalmaSampleFamily
{
    public const string DevakiId = "m-devaki";
    public const string KrishnanId = "m-krishnan";
    public const string LakshmiId = "m-lakshmi";
    public const string NarayananId = "m-narayanan";
    public const string RaghavanId = "m-raghavan";
    public const string SureshId = "m-suresh";
    public const string RameshId = "m-ramesh";
    public const string MeeraId = "m-meera";
    public const string ArjunId = "m-arjun";
    public const string PriyaId = "m-priya";
    public const string AaravId = "m-aarav";
    public const string AnanyaId = "m-ananya";

    public static FamilyTreeGraph CreateDefaultGraph()
    {
        var members = ImmutableArray.Create(
            new FamilyMember(DevakiId, "Devaki Amma", "ദേവകി അമ്മ", BiologicalSexMarker.Female, "Vadakkedath Ancestral House", LineageMode.MatrilinealAncestral, "Thrissur, Kerala", "1938-05-14", "2024-11-02", IsLiving: false, IsMinor: false, HideBirthYear: false, VisibilityCircle.ExtendedFamily, LivingConsentStatus.DeceasedHeritage, FamilyTrustRing.VerifiedVitalRecord, GenerationIndex: -2),
            new FamilyMember(KrishnanId, "Krishnan Nair", "കൃഷ്ണൻ നായർ", BiologicalSexMarker.Male, "Palakkad Illam", LineageMode.Patrilineal, "Palakkad, Kerala", "1932-02-11", "2016-08-19", IsLiving: false, IsMinor: false, HideBirthYear: false, VisibilityCircle.ExtendedFamily, LivingConsentStatus.DeceasedHeritage, FamilyTrustRing.VerifiedVitalRecord, GenerationIndex: -2),
            new FamilyMember(LakshmiId, "Lakshmi Nair", "ലക്ഷ്മി നായർ", BiologicalSexMarker.Female, "Vadakkedath Ancestral House", LineageMode.MatrilinealAncestral, "Thrissur, Kerala", "1962-06-18", null, IsLiving: true, IsMinor: false, HideBirthYear: false, VisibilityCircle.ExtendedFamily, LivingConsentStatus.ConfirmedConsent, FamilyTrustRing.VerifiedVitalRecord, GenerationIndex: -1),
            new FamilyMember(NarayananId, "Narayanan Menon", "നാരായണൻ മേനോൻ", BiologicalSexMarker.Male, "Kizhakkedath", LineageMode.Patrilineal, "Palakkad, Kerala", "1959-10-03", null, IsLiving: true, IsMinor: false, HideBirthYear: false, VisibilityCircle.ExtendedFamily, LivingConsentStatus.ConfirmedConsent, FamilyTrustRing.VerifiedVitalRecord, GenerationIndex: -1),
            new FamilyMember(RaghavanId, "Raghavan Nair", "രാഘവൻ നായർ", BiologicalSexMarker.Male, "Vadakkedath Ancestral House", LineageMode.MatrilinealAncestral, "Kochi, Kerala", "1958-03-21", null, IsLiving: true, IsMinor: false, HideBirthYear: false, VisibilityCircle.ExtendedFamily, LivingConsentStatus.ConfirmedConsent, FamilyTrustRing.VerifiedVitalRecord, GenerationIndex: -1),
            new FamilyMember(SureshId, "Suresh Nair", "സുരേഷ് നായർ", BiologicalSexMarker.Male, "Vadakkedath Ancestral House", LineageMode.MatrilinealAncestral, "Dubai, UAE", "1966-11-09", null, IsLiving: true, IsMinor: false, HideBirthYear: false, VisibilityCircle.PrivateVault, LivingConsentStatus.PrivateDraft, FamilyTrustRing.OralMemoryOrDraft, PrivateContactNote: "+971-50-PRIVATE", GenerationIndex: -1),
            new FamilyMember(RameshId, "Ramesh K.", "രമേശ്", BiologicalSexMarker.Male, "Kizhakkedath", LineageMode.Patrilineal, "Kochi, Kerala", "1964-01-15", null, IsLiving: true, IsMinor: false, HideBirthYear: false, VisibilityCircle.PrivateVault, LivingConsentStatus.ConsentRevoked, FamilyTrustRing.OralMemoryOrDraft, PrivateContactNote: "+91-98-REVOKED", GenerationIndex: -1),
            new FamilyMember(MeeraId, "Meera Nair", "മീര നായർ", BiologicalSexMarker.Female, "Vadakkedath Ancestral House", LineageMode.DualBilateral, "Bengaluru, India", "1990-09-04", null, IsLiving: true, IsMinor: false, HideBirthYear: true, VisibilityCircle.ExtendedFamily, LivingConsentStatus.ConfirmedConsent, FamilyTrustRing.VerifiedVitalRecord, GenerationIndex: 0),
            new FamilyMember(ArjunId, "Arjun Nair", "അർജുൻ നായർ", BiologicalSexMarker.Male, "Vadakkedath Ancestral House", LineageMode.DualBilateral, "Toronto, Canada", "1994-04-27", null, IsLiving: true, IsMinor: false, HideBirthYear: false, VisibilityCircle.ExtendedFamily, LivingConsentStatus.ConfirmedConsent, FamilyTrustRing.VerifiedVitalRecord, GenerationIndex: 0),
            new FamilyMember(PriyaId, "Priya Menon", "പ്രിയ മേനോൻ", BiologicalSexMarker.Female, "Vadakkedath Ancestral House", LineageMode.MatrilinealAncestral, "London, UK", "1988-12-08", null, IsLiving: true, IsMinor: false, HideBirthYear: false, VisibilityCircle.ExtendedFamily, LivingConsentStatus.ConfirmedConsent, FamilyTrustRing.VerifiedVitalRecord, GenerationIndex: 0),
            new FamilyMember(AaravId, "Aarav Nair", "ആരവ്", BiologicalSexMarker.Male, "Vadakkedath Ancestral House", LineageMode.DualBilateral, "Bengaluru, India", "2017-03-12", null, IsLiving: true, IsMinor: true, HideBirthYear: false, VisibilityCircle.CloseHousehold, LivingConsentStatus.GuardianApprovedMinor, FamilyTrustRing.VerifiedVitalRecord, GenerationIndex: 1),
            new FamilyMember(AnanyaId, "Ananya Nair", "അനന്യ", BiologicalSexMarker.Female, "Vadakkedath Ancestral House", LineageMode.Blended, "Bengaluru, India", "2019-07-22", null, IsLiving: true, IsMinor: true, HideBirthYear: false, VisibilityCircle.CloseHousehold, LivingConsentStatus.GuardianApprovedMinor, FamilyTrustRing.VerifiedVitalRecord, GenerationIndex: 1));

        var edges = ImmutableArray.Create(
            new KinshipEdge("e-01", DevakiId, KrishnanId, KinshipEdgeKind.Spouse, FamilyTrustRing.VerifiedVitalRecord, "1957-08-22"),
            new KinshipEdge("e-02", DevakiId, LakshmiId, KinshipEdgeKind.BiologicalParent, FamilyTrustRing.VerifiedVitalRecord),
            new KinshipEdge("e-03", KrishnanId, LakshmiId, KinshipEdgeKind.BiologicalParent, FamilyTrustRing.VerifiedVitalRecord),
            new KinshipEdge("e-04", DevakiId, RaghavanId, KinshipEdgeKind.BiologicalParent, FamilyTrustRing.VerifiedVitalRecord),
            new KinshipEdge("e-05", KrishnanId, RaghavanId, KinshipEdgeKind.BiologicalParent, FamilyTrustRing.VerifiedVitalRecord),
            new KinshipEdge("e-06", DevakiId, SureshId, KinshipEdgeKind.BiologicalParent, FamilyTrustRing.VerifiedVitalRecord),
            new KinshipEdge("e-07", LakshmiId, NarayananId, KinshipEdgeKind.Spouse, FamilyTrustRing.VerifiedVitalRecord, "1986-05-11"),
            new KinshipEdge("e-08", LakshmiId, MeeraId, KinshipEdgeKind.BiologicalParent, FamilyTrustRing.VerifiedVitalRecord),
            new KinshipEdge("e-09", NarayananId, MeeraId, KinshipEdgeKind.BiologicalParent, FamilyTrustRing.VerifiedVitalRecord),
            new KinshipEdge("e-10", LakshmiId, ArjunId, KinshipEdgeKind.BiologicalParent, FamilyTrustRing.VerifiedVitalRecord),
            new KinshipEdge("e-11", NarayananId, ArjunId, KinshipEdgeKind.BiologicalParent, FamilyTrustRing.VerifiedVitalRecord),
            new KinshipEdge("e-12", RaghavanId, PriyaId, KinshipEdgeKind.BiologicalParent, FamilyTrustRing.VerifiedVitalRecord),
            new KinshipEdge("e-13", MeeraId, AaravId, KinshipEdgeKind.BiologicalParent, FamilyTrustRing.VerifiedVitalRecord),
            new KinshipEdge("e-14", MeeraId, AnanyaId, KinshipEdgeKind.AdoptiveParent, FamilyTrustRing.VerifiedVitalRecord));

        var vitals = ImmutableArray.Create(
            new VitalRecord("vr-devaki-birth", DevakiId, "BIRTH REGISTRY", "1938-05-14", "Thrissur Municipal Archive · Kerala", "Patram1.5 OCR · Verified by Meera Nair", "8c4a19e27f03b2a58c4a19e27f03b2a58c4a19e27f03b2a58c4a19e27f0391d2", FamilyTrustRing.VerifiedVitalRecord),
            new VitalRecord("vr-devaki-marr", DevakiId, "MARRIAGE RECORD", "1957-08-22", "Guruvayur · Married Krishnan Nair", "Scanned Wedding Invitation + Registry #418", "3b91f4d08c22a1e43b91f4d08c22a1e43b91f4d08c22a1e43b91f4d08c22a901", FamilyTrustRing.VerifiedVitalRecord),
            new VitalRecord("vr-deed-1948", KrishnanId, "ANCESTRAL DEED", "1948-09-10", "Vadakkedath Nalukettu Courtyard, Thrissur", "1948 Land Deed (Adharam) · SQLCipher Indexed", "9b4e7c112a8f50d39b4e7c112a8f50d39b4e7c112a8f50d39b4e7c112a8ff21a", FamilyTrustRing.VerifiedVitalRecord));

        var stories = ImmutableArray.Create(
            new OralStory(
                StoryId: "story-monsoon-1956",
                StorytellerMemberId: DevakiId,
                Title: "Ammamma Devaki’s Monsoon Courtyard Story (Thrissur, 1956)",
                SourceLanguageCode: "ml-IN",
                TargetLanguageCode: "en-IN",
                DurationLabel: "4m 18s",
                AudioRelativePath: "media/oral/devaki-monsoon-1956.opus",
                Segments: ImmutableArray.Create(
                    new OralTranscriptSegment(
                        42000,
                        115000,
                        "മഴക്കാലത്ത് നടുമുറ്റത്ത് വിളക്ക് കൊളുത്തുമ്പോൾ എല്ലാവരും ഒരുമിച്ച് ഇരുന്ന് മുത്തശ്ശിയുടെ കഥകൾ കേൾക്കുമായിരുന്നു. ഓണത്തിന് നാലുകെട്ടിലെ അടപ്രഥമൻ തയ്യാറാക്കാൻ രാവിലെ അഞ്ചു മണിക്ക് ഉണരുമായിരുന്നു.",
                        "During the monsoon, when the brass Nilavilakku lamp was lit in the central courtyard, everyone gathered together to listen to grandmother’s stories. On Onam morning, we woke at five to prepare the family Ada Pradhaman.")),
                LinkedMemberIds: ImmutableArray.Create(DevakiId, KrishnanId, LakshmiId, RaghavanId, MeeraId),
                MentionedPlaces: ImmutableArray.Create("Palakkad", "Thrissur", "Kochi", "Toronto"),
                VisibilityCircle: VisibilityCircle.ExtendedFamily,
                TrustRing: FamilyTrustRing.OralMemoryOrDraft,
                RecordedAtUtc: new DateTimeOffset(2024, 8, 15, 11, 30, 0, TimeSpan.Zero),
                OralDateDiscrepancyNote: "In this oral recording, Devaki Amma warmly recalls being born around 1936; MemKernel preserves her oral story in Ring [A] while keeping the verified 1938 civil registry intact in Ring [T]."),
            new OralStory(
                StoryId: "story-recipe-ada",
                StorytellerMemberId: DevakiId,
                Title: "Traditional Palakkad Ada Pradhaman — Handed Down 3 Generations",
                SourceLanguageCode: "ml-IN",
                TargetLanguageCode: "en-IN",
                DurationLabel: "2m 10s",
                AudioRelativePath: "media/oral/palakkad-ada-pradhaman.opus",
                Segments: ImmutableArray.Create(
                    new OralTranscriptSegment(
                        0,
                        68000,
                        "ശർക്കര ഉരുക്കി ഒന്നാം തേങ്ങാപ്പാൽ അവസാനം ചേർക്കുമ്പോഴാണ് യഥാർത്ഥ രുചി വരുന്നത്.",
                        "Melt palm jaggery slowly and fold in first-press coconut milk right at the end off the flame for authentic aroma.")),
                LinkedMemberIds: ImmutableArray.Create(DevakiId, LakshmiId, MeeraId),
                MentionedPlaces: ImmutableArray.Create("Palakkad", "Thrissur"),
                VisibilityCircle: VisibilityCircle.BranchCircle,
                TrustRing: FamilyTrustRing.OralMemoryOrDraft,
                RecordedAtUtc: new DateTimeOffset(2024, 9, 10, 9, 0, 0, TimeSpan.Zero)));

        var photos = ImmutableArray.Create(
            new HeirloomPhoto(
                PhotoId: "photo-onam-1968",
                Title: "1968 Onam Courtyard Portrait",
                YearLabel: "1968",
                RelativePath: "media/photos/1968-onam-courtyard.jpg",
                Sha256Hex: "55d1c0a97e42b81f55d1c0a97e42b81f55d1c0a97e42b81f55d1c0a97e42019c",
                ExifGpsStripped: true,
                ContainsRawGpsMetadata: true,
                ManualPins: ImmutableArray.Create(
                    new ManualPhotoPin(RaghavanId, "Valyachan Raghavan", 0.24, 0.35),
                    new ManualPhotoPin(DevakiId, "Ammamma Devaki", 0.58, 0.56)),
                VisibilityCircle: VisibilityCircle.ExtendedFamily,
                HasBiometricFaceEmbedding: false));

        var waypoints = ImmutableArray.Create(
            new AncestralWaypoint("Palakkad Homestead", "Kerala", "India", "1890", "Original paternal farming roots"),
            new AncestralWaypoint("Vadakkedath Nalukettu", "Thrissur, Kerala", "India", "1934", "Matrilineal ancestral courtyard"),
            new AncestralWaypoint("Kochi Harbour Branch", "Ernakulam, Kerala", "India", "1972", "Coastal trade & education branch"),
            new AncestralWaypoint("Toronto Diaspora Home", "Ontario", "Canada", "2008", "Next-generation diaspora branch"));

        var gatherings = ImmutableArray.Create(
            new FamilyGathering(
                GatheringId: "reunion-onam-2026",
                Title: "Vadakkedath Onam Family Reunion & Ammamma’s 80th Tribute",
                Kind: "Reunion",
                StartUtc: new DateTimeOffset(2026, 8, 26, 4, 30, 0, TimeSpan.Zero),
                EndUtc: new DateTimeOffset(2026, 8, 26, 13, 30, 0, TimeSpan.Zero),
                VenueName: "Ancestral Courtyard",
                CityRegion: "Kochi, Kerala",
                VisibilityCircle: VisibilityCircle.ExtendedFamily,
                BranchRsvps: ImmutableArray.Create(
                    new GatheringBranchRsvp("Vadakkedath Maternal Branch (Thrissur & Kochi)", 34, 0, 2, "Elder Care: 3 wheelchair ramps + quiet ground-floor room reserved"),
                    new GatheringBranchRsvp("Kizhakkedath Paternal Branch (Palakkad & Bengaluru)", 18, 0, 4, "Dietary: Traditional vegetarian Onam Sadya + low-sugar payasam tray"),
                    new GatheringBranchRsvp("Diaspora Cousins (Toronto, London, Dubai)", 12, 12, 2, "Live local-network stream + Airport pickup schedule (Circle-only)")),
                Checklist: ImmutableArray.Create(
                    new GatheringChecklistItem("chk-1", "Book ancestral courtyard & shade canopy for elders", "Raghavan (Valyachan)", IsCompleted: true),
                    new GatheringChecklistItem("chk-2", "Confirm vegetarian, diabetic & allergy-safe Onam Sadya menu", "Lakshmi & Priya", IsCompleted: true),
                    new GatheringChecklistItem("chk-3", "Set up quiet Oral-History Recording Booth (capture 5 elders’ voices offline)", "Meera Nair", IsCompleted: false),
                    new GatheringChecklistItem("chk-4", "Generate EXIF-stripped Reunion Photo Album & Tribute Keepsake cards", "Arjun Nair", IsCompleted: false))));

        return new FamilyTreeGraph(
            FamilyTitle: "Vadakkedath & Kizhakkedath Family Vault",
            PrimaryAncestralHouse: "Vadakkedath Ancestral House",
            Members: members,
            Edges: edges,
            VitalRecords: vitals,
            OralStories: stories,
            Photos: photos,
            MigrationWaypoints: waypoints,
            Gatherings: gatherings);
    }
}
