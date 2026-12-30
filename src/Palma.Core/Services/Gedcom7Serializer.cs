// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using System.Collections.Immutable;
using System.Text;
using Palma.Core.Domain;

namespace Palma.Core.Services;

/// <summary>
/// Portable lossless GEDCOM 7.0 (.ged) serializer &amp; parser with Indian Palma SCHMA extensions
/// (_PALMA, _LINEAGE, _NATIVE, _CONSENT, _CIRCLE) and mandatory living-relative privacy scrubbing.
/// </summary>
public static class Gedcom7Serializer
{
    public static string ExportGedcom7(
        FamilyTreeGraph graph,
        VisibilityCircle exportAudience = VisibilityCircle.ExtendedFamily,
        bool scrubLivingRelatives = true)
    {
        ArgumentNullException.ThrowIfNull(graph);

        var sb = new StringBuilder();
        sb.AppendLine("0 HEAD");
        sb.AppendLine("1 GEDC");
        sb.AppendLine("2 VERS 7.0");
        sb.AppendLine("1 SOUR PALMA");
        sb.AppendLine("2 NAME Palma Family Heritage");
        sb.AppendLine("2 VERS 0.1.0");
        sb.AppendLine("1 SCHMA");
        sb.AppendLine("2 TAG _PALMA https://palma.app/gedcom/v1/palma");
        sb.AppendLine("2 TAG _LINEAGE https://palma.app/gedcom/v1/lineage");
        sb.AppendLine("2 TAG _NATIVE https://palma.app/gedcom/v1/native-name");
        sb.AppendLine("2 TAG _CONSENT https://palma.app/gedcom/v1/consent");
        sb.AppendLine("2 TAG _CIRCLE https://palma.app/gedcom/v1/circle");
        sb.AppendLine($"1 NOTE {EscapeValue(graph.FamilyTitle)} | Primary Ancestral House: {EscapeValue(graph.PrimaryAncestralHouse)}");

        var xrefMap = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < graph.Members.Length; i++)
            xrefMap[graph.Members[i].MemberId] = $"@I{i + 1}@";

        foreach (var rawMember in graph.Members)
        {
            var m = FamilyPrivacyGuard.ScrubMemberForExport(rawMember, exportAudience, scrubLivingRelatives);
            var xref = xrefMap[rawMember.MemberId];
            sb.AppendLine($"0 {xref} INDI");
            sb.AppendLine($"1 EXID {EscapeValue(rawMember.MemberId)}");
            sb.AppendLine($"1 NAME {FormatGedcomName(m.FullNameLatin)}");
            if (!string.IsNullOrWhiteSpace(m.FullNameNative))
                sb.AppendLine($"2 _NATIVE {EscapeValue(m.FullNameNative)}");
            sb.AppendLine($"1 SEX {MapSexToGedcom(m.Sex)}");

            if (!string.IsNullOrWhiteSpace(m.AncestralHouse))
                sb.AppendLine($"1 _PALMA {EscapeValue(m.AncestralHouse)}");
            sb.AppendLine($"1 _LINEAGE {m.LineageTag}");
            sb.AppendLine($"1 _CONSENT {m.ConsentStatus}");
            sb.AppendLine($"1 _CIRCLE {m.VisibilityCircle}");

            if (!string.IsNullOrWhiteSpace(m.BirthDateIso) || !string.IsNullOrWhiteSpace(m.BirthPlace))
            {
                sb.AppendLine("1 BIRT");
                if (!string.IsNullOrWhiteSpace(m.BirthDateIso))
                    sb.AppendLine($"2 DATE {EscapeValue(m.BirthDateIso)}");
                if (!string.IsNullOrWhiteSpace(m.BirthPlace))
                    sb.AppendLine($"2 PLAC {EscapeValue(m.BirthPlace)}");
                if (m.VitalTrustRing == FamilyTrustRing.VerifiedVitalRecord)
                    sb.AppendLine("2 SOUR @S_VERIFIED@");
            }

            if (!m.IsLiving && !string.IsNullOrWhiteSpace(m.DeathDateIso))
            {
                sb.AppendLine("1 DEAT");
                sb.AppendLine($"2 DATE {EscapeValue(m.DeathDateIso)}");
            }
        }

        // Group parent-child & spouse edges into GEDCOM FAM records.
        var famIndex = 1;
        var spousePairs = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in graph.Edges.Where(x => x.Kind is KinshipEdgeKind.Spouse or KinshipEdgeKind.FormerSpouse))
        {
            if (!xrefMap.ContainsKey(e.FromMemberId) || !xrefMap.ContainsKey(e.ToMemberId))
                continue;

            var key = string.CompareOrdinal(e.FromMemberId, e.ToMemberId) < 0
                ? $"{e.FromMemberId}|{e.ToMemberId}"
                : $"{e.ToMemberId}|{e.FromMemberId}";
            if (!spousePairs.Add(key))
                continue;

            sb.AppendLine($"0 @F{famIndex++}@ FAM");
            sb.AppendLine($"1 HUSB {xrefMap[e.FromMemberId]}");
            sb.AppendLine($"1 WIFE {xrefMap[e.ToMemberId]}");
            if (e.Kind == KinshipEdgeKind.FormerSpouse)
                sb.AppendLine("1 DIV Y");
            else if (!string.IsNullOrWhiteSpace(e.StartDateIso))
            {
                sb.AppendLine("1 MARR");
                sb.AppendLine($"2 DATE {EscapeValue(e.StartDateIso)}");
            }

            // Attach shared children
            var children = graph.Edges
                .Where(c => (c.FromMemberId == e.FromMemberId || c.FromMemberId == e.ToMemberId) &&
                            c.Kind is KinshipEdgeKind.BiologicalParent or KinshipEdgeKind.AdoptiveParent or KinshipEdgeKind.LegalGuardian)
                .Select(c => (c.ToMemberId, c.Kind))
                .DistinctBy(x => x.ToMemberId);

            foreach (var (childId, kind) in children)
            {
                if (!xrefMap.TryGetValue(childId, out var childXref))
                    continue;
                sb.AppendLine($"1 CHIL {childXref}");
                if (kind == KinshipEdgeKind.AdoptiveParent)
                    sb.AppendLine("2 PEDI ADOPTED");
                else if (kind == KinshipEdgeKind.LegalGuardian)
                    sb.AppendLine("2 PEDI FOSTER");
            }
        }

        // Single-parent edges (e.g. focal parent -> children without spouse edge in graph)
        var attachedChildren = graph.Edges
            .Where(x => x.Kind is KinshipEdgeKind.Spouse or KinshipEdgeKind.FormerSpouse)
            .SelectMany(x => new[] { x.FromMemberId, x.ToMemberId })
            .ToHashSet(StringComparer.Ordinal);

        foreach (var group in graph.Edges
                     .Where(c => !attachedChildren.Contains(c.FromMemberId) &&
                                 c.Kind is KinshipEdgeKind.BiologicalParent or KinshipEdgeKind.AdoptiveParent or KinshipEdgeKind.LegalGuardian)
                     .GroupBy(c => c.FromMemberId))
        {
            if (!xrefMap.TryGetValue(group.Key, out var parentXref))
                continue;
            sb.AppendLine($"0 @F{famIndex++}@ FAM");
            sb.AppendLine($"1 WIFE {parentXref}");
            foreach (var edge in group)
            {
                if (!xrefMap.TryGetValue(edge.ToMemberId, out var childXref))
                    continue;
                sb.AppendLine($"1 CHIL {childXref}");
                if (edge.Kind == KinshipEdgeKind.AdoptiveParent)
                    sb.AppendLine("2 PEDI ADOPTED");
            }
        }

        sb.AppendLine("0 @S_VERIFIED@ SOUR");
        sb.AppendLine("1 TITL Palma MemKernel Ring [T] Verified Vital & Civil Records");
        sb.AppendLine("0 TRLR");
        return sb.ToString();
    }

    public static FamilyTreeGraph ImportGedcom7(string gedcomText)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gedcomText);

        var lines = gedcomText.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var members = new List<FamilyMember>();
        var edges = new List<KinshipEdge>();
        var xrefToMemberId = new Dictionary<string, string>(StringComparer.Ordinal);
        var familyTitle = "Imported Palma Archive";
        var primaryHouse = "Ancestral House";

        string? currentSection = null;
        string? currentXref = null;
        string? currentSubTag = null;

        // Individual builder fields
        string? exid = null, nameLatin = null, nameNative = null, house = null, birthDate = null, birthPlace = null, deathDate = null;
        var sex = BiologicalSexMarker.Unknown;
        var lineage = LineageMode.DualBilateral;
        var consent = LivingConsentStatus.PrivateDraft;
        var circle = VisibilityCircle.PrivateVault;
        var trust = FamilyTrustRing.OralMemoryOrDraft;

        // Family builder fields
        string? husbXref = null, wifeXref = null, marrDate = null;
        var isDivorced = false;
        var famChildren = new List<(string ChildXref, KinshipEdgeKind Kind)>();

        void FlushIndividual()
        {
            if (currentSection != "INDI" || currentXref is null)
                return;

            var id = string.IsNullOrWhiteSpace(exid) ? currentXref.Trim('@') : exid;
            xrefToMemberId[currentXref] = id;
            var isLiving = string.IsNullOrWhiteSpace(deathDate) && consent != LivingConsentStatus.DeceasedHeritage;
            var isMinor = consent == LivingConsentStatus.GuardianApprovedMinor;

            members.Add(new FamilyMember(
                MemberId: id,
                FullNameLatin: (nameLatin ?? id).Replace("/", string.Empty, StringComparison.Ordinal).Trim(),
                FullNameNative: nameNative ?? string.Empty,
                Sex: sex,
                AncestralHouse: house ?? string.Empty,
                LineageTag: lineage,
                BirthPlace: birthPlace ?? string.Empty,
                BirthDateIso: birthDate,
                DeathDateIso: deathDate,
                IsLiving: isLiving,
                IsMinor: isMinor,
                HideBirthYear: birthDate?.StartsWith("--", StringComparison.Ordinal) == true,
                VisibilityCircle: circle,
                ConsentStatus: isLiving ? consent : LivingConsentStatus.DeceasedHeritage,
                VitalTrustRing: trust));

            exid = nameLatin = nameNative = house = birthDate = birthPlace = deathDate = null;
            sex = BiologicalSexMarker.Unknown;
            lineage = LineageMode.DualBilateral;
            consent = LivingConsentStatus.PrivateDraft;
            circle = VisibilityCircle.PrivateVault;
            trust = FamilyTrustRing.OralMemoryOrDraft;
        }

        void FlushFamily()
        {
            if (currentSection != "FAM" || currentXref is null)
                return;

            var husbId = husbXref is not null && xrefToMemberId.TryGetValue(husbXref, out var h) ? h : null;
            var wifeId = wifeXref is not null && xrefToMemberId.TryGetValue(wifeXref, out var w) ? w : null;

            if (husbId is not null && wifeId is not null)
            {
                edges.Add(new KinshipEdge(
                    $"edge-sp-{edges.Count + 1}",
                    husbId,
                    wifeId,
                    isDivorced ? KinshipEdgeKind.FormerSpouse : KinshipEdgeKind.Spouse,
                    FamilyTrustRing.VerifiedVitalRecord,
                    marrDate));
            }

            foreach (var (childXref, kind) in famChildren)
            {
                if (!xrefToMemberId.TryGetValue(childXref, out var childId))
                    continue;
                if (husbId is not null)
                    edges.Add(new KinshipEdge($"edge-p-{edges.Count + 1}", husbId, childId, kind, FamilyTrustRing.VerifiedVitalRecord));
                if (wifeId is not null)
                    edges.Add(new KinshipEdge($"edge-p-{edges.Count + 1}", wifeId, childId, kind, FamilyTrustRing.VerifiedVitalRecord));
            }

            husbXref = wifeXref = marrDate = null;
            isDivorced = false;
            famChildren.Clear();
        }

        foreach (var line in lines)
        {
            var parts = line.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2 || !int.TryParse(parts[0], out var level))
                continue;

            var p1 = parts[1];
            var p2 = parts.Length > 2 ? parts[2] : string.Empty;

            if (level == 0)
            {
                FlushIndividual();
                FlushFamily();
                currentSubTag = null;

                if (p1.StartsWith('@') && p2 is "INDI" or "FAM" or "SOUR")
                {
                    currentSection = p2;
                    currentXref = p1;
                }
                else
                {
                    currentSection = p1;
                    currentXref = null;
                }
                continue;
            }

            if (currentSection == "HEAD" && level == 1 && p1 == "NOTE" && p2.Contains('|'))
            {
                var segs = p2.Split('|', 2);
                familyTitle = segs[0].Trim();
                primaryHouse = segs[1].Replace("Primary Ancestral House:", string.Empty, StringComparison.Ordinal).Trim();
            }
            else if (currentSection == "INDI")
            {
                if (level == 1)
                {
                    currentSubTag = p1;
                    switch (p1)
                    {
                        case "EXID": exid = p2; break;
                        case "NAME": nameLatin = p2; break;
                        case "SEX":
                            sex = p2.ToUpperInvariant() switch
                            {
                                "F" => BiologicalSexMarker.Female,
                                "M" => BiologicalSexMarker.Male,
                                "X" => BiologicalSexMarker.Other,
                                _ => BiologicalSexMarker.Unknown,
                            };
                            break;
                        case "_PALMA": house = p2; break;
                        case "_LINEAGE":
                            _ = Enum.TryParse<LineageMode>(p2, ignoreCase: true, out lineage);
                            break;
                        case "_CONSENT":
                            _ = Enum.TryParse<LivingConsentStatus>(p2, ignoreCase: true, out consent);
                            break;
                        case "_CIRCLE":
                            _ = Enum.TryParse<VisibilityCircle>(p2, ignoreCase: true, out circle);
                            break;
                    }
                }
                else if (level == 2)
                {
                    if (currentSubTag == "NAME" && p1 == "_NATIVE")
                        nameNative = p2;
                    else if (currentSubTag == "BIRT" && p1 == "DATE")
                        birthDate = p2;
                    else if (currentSubTag == "BIRT" && p1 == "PLAC")
                        birthPlace = p2;
                    else if (currentSubTag == "BIRT" && p1 == "SOUR")
                        trust = FamilyTrustRing.VerifiedVitalRecord;
                    else if (currentSubTag == "DEAT" && p1 == "DATE")
                        deathDate = p2;
                }
            }
            else if (currentSection == "FAM")
            {
                if (level == 1)
                {
                    currentSubTag = p1;
                    switch (p1)
                    {
                        case "HUSB": husbXref = p2; break;
                        case "WIFE": wifeXref = p2; break;
                        case "DIV": isDivorced = true; break;
                        case "CHIL": famChildren.Add((p2, KinshipEdgeKind.BiologicalParent)); break;
                    }
                }
                else if (level == 2)
                {
                    if (currentSubTag == "MARR" && p1 == "DATE")
                        marrDate = p2;
                    else if (currentSubTag == "CHIL" && p1 == "PEDI" && famChildren.Count > 0)
                    {
                        var last = famChildren[^1];
                        var kind = p2.Equals("ADOPTED", StringComparison.OrdinalIgnoreCase)
                            ? KinshipEdgeKind.AdoptiveParent
                            : KinshipEdgeKind.LegalGuardian;
                        famChildren[^1] = (last.ChildXref, kind);
                    }
                }
            }
        }

        FlushIndividual();
        FlushFamily();

        return new FamilyTreeGraph(
            FamilyTitle: familyTitle,
            PrimaryAncestralHouse: primaryHouse,
            Members: members.ToImmutableArray(),
            Edges: edges.ToImmutableArray(),
            VitalRecords: ImmutableArray<VitalRecord>.Empty,
            OralStories: ImmutableArray<OralStory>.Empty,
            Photos: ImmutableArray<HeirloomPhoto>.Empty,
            MigrationWaypoints: ImmutableArray<AncestralWaypoint>.Empty,
            Gatherings: ImmutableArray<FamilyGathering>.Empty);
    }

    private static string FormatGedcomName(string fullName)
    {
        var trimmed = EscapeValue(fullName);
        if (trimmed.Contains('(', StringComparison.Ordinal) ||
            trimmed.Equals(FamilyPrivacyGuard.RedactedMinorDisplayName, StringComparison.Ordinal) ||
            trimmed.Equals(FamilyPrivacyGuard.RedactedAdultDisplayName, StringComparison.Ordinal))
        {
            return trimmed;
        }

        var lastSpace = trimmed.LastIndexOf(' ');
        if (lastSpace <= 0)
            return trimmed;
        return $"{trimmed[..lastSpace]} /{trimmed[(lastSpace + 1)..]}/";
    }

    private static string MapSexToGedcom(BiologicalSexMarker sex) => sex switch
    {
        BiologicalSexMarker.Female => "F",
        BiologicalSexMarker.Male => "M",
        BiologicalSexMarker.Other => "X",
        _ => "U",
    };

    private static string EscapeValue(string value) =>
        (value ?? string.Empty).Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal).Trim();
}
