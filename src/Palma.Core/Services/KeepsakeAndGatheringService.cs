// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using System.Collections.Immutable;
using System.Net;
using System.Text;
using Palma.Core.Domain;

namespace Palma.Core.Services;

/// <summary>
/// Generates offline printable/shareable Family Keepsake SVG Cards (LTR &amp; RTL Urdu/Arabic),
/// consent-aware Family Milestones, and offline standards-compliant .ics Gathering invitations.
/// </summary>
public static class KeepsakeAndGatheringService
{
    public static ImmutableArray<FamilyMilestone> DeriveConsentAwareMilestones(
        FamilyTreeGraph graph,
        VisibilityCircle viewerCircle = VisibilityCircle.ExtendedFamily)
    {
        ArgumentNullException.ThrowIfNull(graph);
        var list = ImmutableArray.CreateBuilder<FamilyMilestone>();

        foreach (var g in graph.Gatherings)
        {
            if (g.VisibilityCircle < viewerCircle && viewerCircle != VisibilityCircle.PrivateVault)
                continue;
            var totalRsvps = g.BranchRsvps.Sum(b => b.AttendingCount);
            list.Add(new FamilyMilestone(
                $"ms-gath-{g.GatheringId}",
                string.Empty,
                g.Kind.ToUpperInvariant(),
                g.StartUtc.ToString("MMM dd"),
                g.Title,
                $"{g.VisibilityCircle} · {totalRsvps} RSVPs · {g.CityRegion}",
                g.VisibilityCircle,
                IsMemorial: false));
        }

        foreach (var raw in graph.Members)
        {
            if (raw.IsLiving && !FamilyPrivacyGuard.CanIncludeUnredacted(raw, viewerCircle))
                continue;

            var scrubbed = FamilyPrivacyGuard.ScrubMemberForExport(raw, viewerCircle, scrubLivingRelatives: true);
            if (!raw.IsLiving && !string.IsNullOrWhiteSpace(raw.DeathDateIso) && raw.DeathDateIso.Length >= 10)
            {
                list.Add(new FamilyMilestone(
                    $"ms-mem-{raw.MemberId}",
                    raw.MemberId,
                    "MEMORIAL",
                    raw.DeathDateIso[5..10],
                    $"Remembering {raw.FullNameLatin}",
                    "Compassionate Memorial Mode · Play preserved oral story [A]",
                    raw.VisibilityCircle,
                    IsMemorial: true));
            }
            else if (raw.IsLiving && !string.IsNullOrWhiteSpace(scrubbed.BirthDateIso))
            {
                var datePart = scrubbed.BirthDateIso.StartsWith("--", StringComparison.Ordinal)
                    ? scrubbed.BirthDateIso[2..]
                    : (scrubbed.BirthDateIso.Length >= 10 ? scrubbed.BirthDateIso[5..10] : scrubbed.BirthDateIso);
                var note = raw.HideBirthYear
                    ? "Day & Month Only · Birth Year Hidden [U]"
                    : $"{raw.AncestralHouse} · Record 30s voice wish";
                list.Add(new FamilyMilestone(
                    $"ms-bday-{raw.MemberId}",
                    raw.MemberId,
                    "BIRTHDAY",
                    datePart,
                    $"{raw.FullNameLatin}’s Birthday",
                    note,
                    raw.VisibilityCircle,
                    IsMemorial: false));
            }
        }

        return list.ToImmutable();
    }

    public static string ExportGatheringToIcs(FamilyGathering gathering)
    {
        ArgumentNullException.ThrowIfNull(gathering);
        var sb = new StringBuilder();
        sb.AppendLine("BEGIN:VCALENDAR");
        sb.AppendLine("VERSION:2.0");
        sb.AppendLine("PRODID:-//Palma//Family Gatherings 0.1.0//EN");
        sb.AppendLine("CALSCALE:GREGORIAN");
        sb.AppendLine("BEGIN:VEVENT");
        sb.AppendLine($"UID:{gathering.GatheringId}@palma.app");
        sb.AppendLine($"DTSTAMP:{DateTimeOffset.UtcNow:yyyyMMddTHHmmssZ}");
        sb.AppendLine($"DTSTART:{gathering.StartUtc:yyyyMMddTHHmmssZ}");
        sb.AppendLine($"DTEND:{gathering.EndUtc:yyyyMMddTHHmmssZ}");
        sb.AppendLine($"SUMMARY:{gathering.Title}");
        sb.AppendLine($"LOCATION:{gathering.VenueName}, {gathering.CityRegion}");
        sb.AppendLine($"DESCRIPTION:Palma Circle={gathering.VisibilityCircle} | Branches={gathering.BranchRsvps.Length} | Zero Cloud Tracking");
        sb.AppendLine("END:VEVENT");
        sb.AppendLine("END:VCALENDAR");
        return sb.ToString();
    }

    /// <summary>
    /// Renders a clean standalone printable SVG Keepsake Card supporting LTR (Malayalam/English)
    /// and RTL (Urdu/Kashmiri/Sindhi) layouts while enforcing living-relative privacy scrubbing.
    /// </summary>
    public static string ExportKeepsakeCardSvg(
        FamilyMember member,
        OralStory? featuredStory,
        string languageCode,
        bool isRtl,
        VisibilityCircle exportAudience = VisibilityCircle.ExtendedFamily)
    {
        ArgumentNullException.ThrowIfNull(member);
        var safeMember = FamilyPrivacyGuard.ScrubMemberForExport(member, exportAudience, scrubLivingRelatives: true);

        var dirAttr = isRtl ? "rtl" : "ltr";
        var anchor = isRtl ? "end" : "start";
        var textX = isRtl ? "760" : "40";
        var heading = isRtl
            ? "پالما · خاندانی شجرہ اور زبانی یادیں"
            : $"Palma · {safeMember.FullNameLatin}";
        var subline = isRtl
            ? "نسلوں کو جوڑنا، خاندانوں کو متحد رکھنا — مقامی انکرپٹڈ محفوظ خاندانی ریکارڈ"
            : $"{safeMember.FullNameNative} · {safeMember.AncestralHouse} · {safeMember.BirthDateIso ?? "Private"}";
        var storyExcerpt = featuredStory?.Segments.FirstOrDefault()?.TranslatedText
            ?? (isRtl
                ? "مصدقہ خاندانی ریکارڈ [T] اور زبانی یادداشتیں [A] الگ محفوظ ہیں۔"
                : "Verified vital records [T] stay separate from preserved oral family memories [A].");

        return $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="800" height="460" viewBox="0 0 800 460" direction="{dirAttr}">
              <rect width="800" height="460" rx="20" fill="#FAF7F5" stroke="#7A532E" stroke-width="3" />
              <rect x="0" y="0" width="800" height="6" fill="#9B1D34" />
              <text x="{textX}" y="68" text-anchor="{anchor}" fill="#9B1D34" font-family="Inter, Noto Sans Arabic, Noto Sans Malayalam, sans-serif" font-size="28" font-weight="700">{WebUtility.HtmlEncode(heading)}</text>
              <text x="{textX}" y="106" text-anchor="{anchor}" fill="#4A3539" font-family="Inter, Noto Sans Arabic, Noto Sans Malayalam, sans-serif" font-size="16">{WebUtility.HtmlEncode(subline)}</text>
              <rect x="40" y="140" width="720" height="210" rx="14" fill="#FFFFFF" stroke="#9B1D34" stroke-opacity="0.24" />
              <text x="{textX}" y="182" text-anchor="{anchor}" fill="#7A532E" font-family="JetBrains Mono, monospace" font-size="13" font-weight="700">[T] VERIFIED VITAL  ·  [A] ORAL MEMORY  ·  LANG: {WebUtility.HtmlEncode(languageCode)}</text>
              <text x="{textX}" y="226" text-anchor="{anchor}" fill="#1C1113" font-family="Inter, Noto Sans Arabic, Noto Sans Malayalam, sans-serif" font-size="16">{WebUtility.HtmlEncode(storyExcerpt)}</text>
              <text x="{textX}" y="418" text-anchor="{anchor}" fill="#9B1D34" font-family="JetBrains Mono, monospace" font-size="12" font-weight="600">PALMA OFFLINE KEEPSAKE · LIVING MINORS PROTECTED [U] · ZERO CLOUD</text>
            </svg>
            """;
    }
}
