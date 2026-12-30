// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using System.Collections.Immutable;

namespace Palma.Core.Domain;

/// <summary>
/// Maps directly onto MemKernel U &gt; T &gt; A trust-ring precedence:
/// [U] User Privacy Locks &amp; Consent Rules &gt; [T] Verified Vital/Civil Records &gt; [A] Anecdotal Oral Stories.
/// </summary>
public enum FamilyTrustRing
{
    UserPrivacyLock = 0,
    VerifiedVitalRecord = 1,
    OralMemoryOrDraft = 2,
}

public enum VisibilityCircle
{
    PrivateVault = 0,
    CloseHousehold = 1,
    BranchCircle = 2,
    ExtendedFamily = 3,
}

public enum LivingConsentStatus
{
    PrivateDraft = 0,
    ConsentRequested = 1,
    ConfirmedConsent = 2,
    GuardianApprovedMinor = 3,
    ConsentRevoked = 4,
    DeceasedHeritage = 5,
}

public enum KinshipEdgeKind
{
    BiologicalParent = 0,
    AdoptiveParent = 1,
    StepParent = 2,
    LegalGuardian = 3,
    Spouse = 4,
    FormerSpouse = 5,
}

public enum LineageMode
{
    MatrilinealAncestral = 0,
    Patrilineal = 1,
    DualBilateral = 2,
    Blended = 3,
}

public enum BiologicalSexMarker
{
    Unknown = 0,
    Female = 1,
    Male = 2,
    Other = 3,
}

public enum PalmaLanguageTrack
{
    Indic = 0,
    Global = 1,
}

public sealed record FamilyMember(
    string MemberId,
    string FullNameLatin,
    string FullNameNative,
    BiologicalSexMarker Sex,
    string AncestralHouse,
    LineageMode LineageTag,
    string BirthPlace,
    string? BirthDateIso,
    string? DeathDateIso,
    bool IsLiving,
    bool IsMinor,
    bool HideBirthYear,
    VisibilityCircle VisibilityCircle,
    LivingConsentStatus ConsentStatus,
    FamilyTrustRing VitalTrustRing,
    string? PrivateContactNote = null,
    int GenerationIndex = 0)
{
    public int? BirthYear =>
        !string.IsNullOrWhiteSpace(BirthDateIso) && BirthDateIso.Length >= 4 && int.TryParse(BirthDateIso[..4], out var y)
            ? y
            : null;
}

public sealed record KinshipEdge(
    string EdgeId,
    string FromMemberId,
    string ToMemberId,
    KinshipEdgeKind Kind,
    FamilyTrustRing TrustRing,
    string? StartDateIso = null,
    string? EndDateIso = null);

public sealed record VitalRecord(
    string RecordId,
    string MemberId,
    string RecordKind,
    string EventDateIso,
    string PlaceName,
    string CitationText,
    string ArtifactSha256,
    FamilyTrustRing TrustRing);

public sealed record OralTranscriptSegment(
    int StartMs,
    int EndMs,
    string OriginalText,
    string TranslatedText);

public sealed record OralStory(
    string StoryId,
    string StorytellerMemberId,
    string Title,
    string SourceLanguageCode,
    string TargetLanguageCode,
    string DurationLabel,
    string AudioRelativePath,
    ImmutableArray<OralTranscriptSegment> Segments,
    ImmutableArray<string> LinkedMemberIds,
    ImmutableArray<string> MentionedPlaces,
    VisibilityCircle VisibilityCircle,
    FamilyTrustRing TrustRing,
    DateTimeOffset RecordedAtUtc,
    string? OralDateDiscrepancyNote = null);

public sealed record ManualPhotoPin(
    string MemberId,
    string Label,
    double NormalizedX,
    double NormalizedY);

public sealed record HeirloomPhoto(
    string PhotoId,
    string Title,
    string YearLabel,
    string RelativePath,
    string Sha256Hex,
    bool ExifGpsStripped,
    bool ContainsRawGpsMetadata,
    ImmutableArray<ManualPhotoPin> ManualPins,
    VisibilityCircle VisibilityCircle,
    bool HasBiometricFaceEmbedding = false);

public sealed record AncestralWaypoint(
    string PlaceName,
    string RegionState,
    string Country,
    string EraLabel,
    string Notes);

public sealed record GatheringBranchRsvp(
    string BranchName,
    int AttendingCount,
    int VirtualCount,
    int PendingCount,
    string ElderCareAndDietaryNote);

public sealed record GatheringChecklistItem(
    string ItemId,
    string TaskTitle,
    string OwnerName,
    bool IsCompleted);

public sealed record FamilyGathering(
    string GatheringId,
    string Title,
    string Kind,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string VenueName,
    string CityRegion,
    VisibilityCircle VisibilityCircle,
    ImmutableArray<GatheringBranchRsvp> BranchRsvps,
    ImmutableArray<GatheringChecklistItem> Checklist);

public sealed record FamilyMilestone(
    string MilestoneId,
    string MemberId,
    string Kind,
    string DateDisplay,
    string Title,
    string Subtitle,
    VisibilityCircle VisibilityCircle,
    bool IsMemorial);

public sealed record FamilyTreeGraph(
    string FamilyTitle,
    string PrimaryAncestralHouse,
    ImmutableArray<FamilyMember> Members,
    ImmutableArray<KinshipEdge> Edges,
    ImmutableArray<VitalRecord> VitalRecords,
    ImmutableArray<OralStory> OralStories,
    ImmutableArray<HeirloomPhoto> Photos,
    ImmutableArray<AncestralWaypoint> MigrationWaypoints,
    ImmutableArray<FamilyGathering> Gatherings);

public sealed record KinshipLanguageDescriptor(
    string Code,
    string Name,
    string NativeName,
    bool IsRtl,
    string Script);

public sealed record KinshipTitleRule(
    string Native,
    string Roman,
    string English);

public sealed record KinshipPack(
    string SchemaVersion,
    string PackId,
    string DisplayName,
    ImmutableArray<string> LineageModes,
    ImmutableArray<string> DefaultFestivals,
    ImmutableArray<KinshipLanguageDescriptor> Languages,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, KinshipTitleRule>> KinshipRules);

public sealed record KinshipPathStep(
    int StepIndex,
    string MemberId,
    string MemberName,
    string RelationFromPrevious,
    FamilyTrustRing TrustRing);

public sealed record KinshipPathResolution(
    string FromMemberId,
    string ToMemberId,
    string KinshipCode,
    string LanguageCode,
    string NativeTitle,
    string RomanizedTitle,
    string EnglishDescription,
    bool IncludesAdoptiveOrGuardianBond,
    ImmutableArray<KinshipPathStep> Steps,
    IReadOnlyDictionary<string, string> RegionalEquivalents);

public sealed record PrivacyRedactionEntry(
    string SubjectName,
    string LocalVaultSummary,
    string ScrubbedExportSummary,
    string ActionBadge,
    bool WasRedacted);

public sealed record PrivacyRedactionPreview(
    int DeceasedIncludedCount,
    int ConsentedLivingIncludedCount,
    int LivingMinorsProtectedCount,
    int UnconsentedOrRevokedMaskedCount,
    int ExifGpsPhotosStrippedCount,
    ImmutableArray<PrivacyRedactionEntry> Entries);

public sealed record CourtyardFeedItem(
    string Id,
    string PrimaryBadge,
    string TrustBadge,
    string MetaRight,
    string Title,
    string Subtitle,
    FamilyTrustRing TrustRing);

public sealed record PalmaAccessibilityProfile(
    string ActiveLanguageCode,
    string ActiveKinshipPackId,
    bool ElderModeEnabled,
    double FontScaleMultiplier,
    bool HighContrastSolidGlass,
    bool OptionalE2eeSyncEnabled,
    bool ScrubLivingOnExportDefault);

public sealed record PalmaRuntimeStatus(
    bool IsNativeAvaReady,
    bool IsMemKernelNativeActive,
    bool IsOfflineOnlyDefault,
    PalmaLanguageTrack ActiveLanguageTrack,
    string ActiveEngineSummary,
    long MemKernelUsedBytes,
    long MemKernelCapacityBytes);
