// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using System.Collections.Immutable;
using Palma.Core.Domain;

namespace Palma.Core.Services;

/// <summary>
/// Deterministic offline Indian (22-language matrilineal/patrilineal) &amp; Global Kinship Path Resolver.
/// Computes shortest multi-generational relationship paths, elder/younger sibling seniority,
/// adoptive &amp; guardian bonds, and regional kinship equivalents (Valyachan, Ammamma, Mamaji, Thaimaman, etc.).
/// </summary>
public sealed class KinshipPathResolver
{
    private readonly KinshipPackRegistry _packRegistry;

    public KinshipPathResolver(KinshipPackRegistry? packRegistry = null)
    {
        _packRegistry = packRegistry ?? new KinshipPackRegistry();
    }

    public KinshipPathResolution ResolvePath(
        FamilyTreeGraph graph,
        string fromMemberId,
        string toMemberId,
        string languageCode = "ml-IN",
        string? packId = null)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentException.ThrowIfNullOrWhiteSpace(fromMemberId);
        ArgumentException.ThrowIfNullOrWhiteSpace(toMemberId);

        var members = graph.Members.ToDictionary(m => m.MemberId, StringComparer.Ordinal);
        if (!members.TryGetValue(fromMemberId, out var start))
            throw new KeyNotFoundException($"Focal member '{fromMemberId}' not found.");
        if (!members.TryGetValue(toMemberId, out var target))
            throw new KeyNotFoundException($"Target member '{toMemberId}' not found.");

        if (string.Equals(fromMemberId, toMemberId, StringComparison.Ordinal))
        {
            return new KinshipPathResolution(
                fromMemberId, toMemberId, "SELF", languageCode,
                start.FullNameNative, "Self", "Focal Person (You)",
                IncludesAdoptiveOrGuardianBond: false,
                Steps: ImmutableArray.Create(new KinshipPathStep(1, start.MemberId, start.FullNameLatin, "Focal Self", start.VitalTrustRing)),
                RegionalEquivalents: new Dictionary<string, string> { ["en-US"] = "Self" });
        }

        // Build directed traversal adjacency (Up = to parent, Down = to child, Lateral = spouse).
        var adj = new Dictionary<string, List<GraphHop>>(StringComparer.Ordinal);
        void AddHop(string u, GraphHop hop)
        {
            if (!adj.TryGetValue(u, out var list))
            {
                list = [];
                adj[u] = list;
            }
            list.Add(hop);
        }

        foreach (var e in graph.Edges)
        {
            if (!members.ContainsKey(e.FromMemberId) || !members.ContainsKey(e.ToMemberId))
                continue;

            switch (e.Kind)
            {
                case KinshipEdgeKind.BiologicalParent:
                case KinshipEdgeKind.AdoptiveParent:
                case KinshipEdgeKind.StepParent:
                case KinshipEdgeKind.LegalGuardian:
                    // Edge direction is Parent (From) -> Child (To)
                    AddHop(e.ToMemberId, new GraphHop(e.FromMemberId, HopDirection.Parent, e.Kind));
                    AddHop(e.FromMemberId, new GraphHop(e.ToMemberId, HopDirection.Child, e.Kind));
                    break;
                case KinshipEdgeKind.Spouse:
                case KinshipEdgeKind.FormerSpouse:
                    AddHop(e.FromMemberId, new GraphHop(e.ToMemberId, HopDirection.Spouse, e.Kind));
                    AddHop(e.ToMemberId, new GraphHop(e.FromMemberId, HopDirection.Spouse, e.Kind));
                    break;
            }
        }

        // BFS shortest path
        var visited = new HashSet<string>(StringComparer.Ordinal) { fromMemberId };
        var parentMap = new Dictionary<string, (string PrevId, GraphHop Hop)>(StringComparer.Ordinal);
        var queue = new Queue<string>();
        queue.Enqueue(fromMemberId);

        var found = false;
        while (queue.Count > 0)
        {
            var curr = queue.Dequeue();
            if (string.Equals(curr, toMemberId, StringComparison.Ordinal))
            {
                found = true;
                break;
            }

            if (!adj.TryGetValue(curr, out var hops))
                continue;

            foreach (var hop in hops)
            {
                if (visited.Add(hop.TargetId))
                {
                    parentMap[hop.TargetId] = (curr, hop);
                    queue.Enqueue(hop.TargetId);
                }
            }
        }

        if (!found)
        {
            return new KinshipPathResolution(
                fromMemberId, toMemberId, "UNLINKED", languageCode,
                "Extended Relative", "Extended Relative", "No direct kinship path linked yet",
                IncludesAdoptiveOrGuardianBond: false,
                Steps: ImmutableArray.Create(
                    new KinshipPathStep(1, start.MemberId, start.FullNameLatin, "Focal Self", start.VitalTrustRing),
                    new KinshipPathStep(2, target.MemberId, target.FullNameLatin, "Unlinked Branch", target.VitalTrustRing)),
                RegionalEquivalents: new Dictionary<string, string>());
        }

        // Reconstruct hop chain
        var chain = new List<(string FromId, string ToId, GraphHop Hop)>();
        var cursor = toMemberId;
        while (!string.Equals(cursor, fromMemberId, StringComparison.Ordinal))
        {
            var (prev, hop) = parentMap[cursor];
            chain.Add((prev, cursor, hop));
            cursor = prev;
        }
        chain.Reverse();

        var hasAdoptiveOrGuardian = chain.Any(c =>
            c.Hop.EdgeKind is KinshipEdgeKind.AdoptiveParent or KinshipEdgeKind.LegalGuardian);

        var code = ComputeKinshipCode(chain, members, start, target);
        var rule = _packRegistry.LookupRule(languageCode, code, packId);

        var nativeTitle = rule?.Native ?? code;
        var romanTitle = rule?.Roman ?? code;
        var englishDesc = rule?.English ?? $"Extended Kinship ({code})";

        // Build human-readable steps
        var steps = ImmutableArray.CreateBuilder<KinshipPathStep>(chain.Count + 1);
        steps.Add(new KinshipPathStep(1, start.MemberId, start.FullNameLatin, "Focal Self", start.VitalTrustRing));
        for (var i = 0; i < chain.Count; i++)
        {
            var hop = chain[i];
            var m = members[hop.ToId];
            var relLabel = DescribeHop(hop.Hop, m);
            steps.Add(new KinshipPathStep(i + 2, m.MemberId, m.FullNameLatin, relLabel, m.VitalTrustRing));
        }

        // Build cross-language equivalents (Malayalam, Hindi, Tamil, Telugu, Kannada, Urdu, Global)
        var equivalents = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var eqLang in new[] { "ml-IN", "hi-IN", "ta-IN", "te-IN", "kn-IN", "ur-IN", "en-US" })
        {
            var r = _packRegistry.LookupRule(eqLang, code, eqLang == "en-US" ? KinshipPackRegistry.GlobalPackId : KinshipPackRegistry.IndiaPackId);
            if (r is not null)
                equivalents[eqLang] = $"{r.Native} ({r.Roman})";
        }

        return new KinshipPathResolution(
            FromMemberId: fromMemberId,
            ToMemberId: toMemberId,
            KinshipCode: code,
            LanguageCode: languageCode,
            NativeTitle: nativeTitle,
            RomanizedTitle: romanTitle,
            EnglishDescription: englishDesc,
            IncludesAdoptiveOrGuardianBond: hasAdoptiveOrGuardian,
            Steps: steps.ToImmutable(),
            RegionalEquivalents: equivalents);
    }

    private static string ComputeKinshipCode(
        List<(string FromId, string ToId, GraphHop Hop)> chain,
        Dictionary<string, FamilyMember> members,
        FamilyMember start,
        FamilyMember target)
    {
        // 1-hop direct relations
        if (chain.Count == 1)
        {
            var h = chain[0].Hop;
            if (h.Direction == HopDirection.Parent)
                return target.Sex == BiologicalSexMarker.Female ? "M" : "F";
            if (h.Direction == HopDirection.Child)
            {
                var baseChild = target.Sex == BiologicalSexMarker.Female ? "D" : "S";
                return h.EdgeKind == KinshipEdgeKind.AdoptiveParent ? $"{baseChild}.ADOPT" : baseChild;
            }
            if (h.Direction == HopDirection.Spouse)
                return h.EdgeKind == KinshipEdgeKind.FormerSpouse ? "EX_SPOUSE" : "SPOUSE";
        }

        // 2-hop relations: Grandparents (Up, Up) or Siblings (Up, Down)
        if (chain.Count == 2)
        {
            var h0 = chain[0].Hop;
            var h1 = chain[1].Hop;
            var mid = members[chain[0].ToId];

            if (h0.Direction == HopDirection.Parent && h1.Direction == HopDirection.Parent)
            {
                var side = mid.Sex == BiologicalSexMarker.Female ? "M" : "F";
                var gp = target.Sex == BiologicalSexMarker.Female ? "M" : "F";
                return $"{side}.{gp}";
            }

            if (h0.Direction == HopDirection.Parent && h1.Direction == HopDirection.Child)
            {
                var sib = target.Sex == BiologicalSexMarker.Female ? "Z" : "B";
                var seniority = CompareSeniority(target, start);
                return $"{sib}{seniority}";
            }
        }

        // 3-hop relations: Maternal/Paternal Uncles & Aunts (Up -> Up -> Down)
        if (chain.Count == 3 &&
            chain[0].Hop.Direction == HopDirection.Parent &&
            chain[1].Hop.Direction == HopDirection.Parent &&
            chain[2].Hop.Direction == HopDirection.Child)
        {
            var parent = members[chain[0].ToId];
            var side = parent.Sex == BiologicalSexMarker.Female ? "M" : "F";
            var uncleOrAunt = target.Sex == BiologicalSexMarker.Female ? "Z" : "B";
            var seniority = CompareSeniority(target, parent);
            return $"{side}.{uncleOrAunt}{seniority}";
        }

        // 4-hop relations: First Cousins (Up -> Up -> Down -> Down)
        if (chain.Count == 4 &&
            chain[0].Hop.Direction == HopDirection.Parent &&
            chain[1].Hop.Direction == HopDirection.Parent &&
            chain[2].Hop.Direction == HopDirection.Child &&
            chain[3].Hop.Direction == HopDirection.Child)
        {
            var parent = members[chain[0].ToId];
            var uncleAunt = members[chain[2].ToId];
            var side = parent.Sex == BiologicalSexMarker.Female ? "M" : "F";
            var ua = uncleAunt.Sex == BiologicalSexMarker.Female ? "Z" : "B";
            var child = target.Sex == BiologicalSexMarker.Female ? "D" : "S";
            return $"{side}.{ua}.{child}";
        }

        // Generic fallback encoding
        return string.Join(".", chain.Select(c => c.Hop.Direction switch
        {
            HopDirection.Parent => members[c.ToId].Sex == BiologicalSexMarker.Female ? "M" : "F",
            HopDirection.Child => members[c.ToId].Sex == BiologicalSexMarker.Female ? "D" : "S",
            _ => "SP",
        }));
    }

    private static string CompareSeniority(FamilyMember candidate, FamilyMember reference)
    {
        if (candidate.BirthYear is int cy && reference.BirthYear is int ry)
            return cy < ry ? "+" : "-";
        return string.Empty;
    }

    private static string DescribeHop(GraphHop hop, FamilyMember target) => hop.Direction switch
    {
        HopDirection.Parent => hop.EdgeKind switch
        {
            KinshipEdgeKind.AdoptiveParent => target.Sex == BiologicalSexMarker.Female ? "Adoptive Mother" : "Adoptive Father",
            KinshipEdgeKind.LegalGuardian => "Legal Guardian",
            _ => target.Sex == BiologicalSexMarker.Female ? "Mother" : "Father",
        },
        HopDirection.Child => hop.EdgeKind switch
        {
            KinshipEdgeKind.AdoptiveParent => target.Sex == BiologicalSexMarker.Female ? "Adoptive Daughter" : "Adoptive Son",
            KinshipEdgeKind.LegalGuardian => "Ward",
            _ => target.Sex == BiologicalSexMarker.Female ? "Daughter" : "Son",
        },
        _ => hop.EdgeKind == KinshipEdgeKind.FormerSpouse ? "Former Spouse" : "Spouse",
    };

    private enum HopDirection { Parent, Child, Spouse }
    private sealed record GraphHop(string TargetId, HopDirection Direction, KinshipEdgeKind EdgeKind);
}
