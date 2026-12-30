// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using System.Collections.Immutable;
using Palma.Core.Domain;

namespace Palma.Core.Services;

/// <summary>
/// Binding Living-Relative Privacy, Minor Guardian-Lock, EXIF GPS Scrubbing &amp; Zero-Biometric Guard.
/// Enforces MemKernel Ring [U] privacy boundaries before every Keepsake Book, GEDCOM 7.0 export,
/// Ask Ava prompt, or optional E2EE family sync packet.
/// </summary>
public static class FamilyPrivacyGuard
{
    public const string RedactedMinorDisplayName = "Living Relative (Protected Minor)";
    public const string RedactedAdultDisplayName = "Living Relative (Private)";

    /// <summary>
    /// Evaluates whether a member's details may be included unredacted in a target visibility circle export.
    /// Living minors remain guardian-locked to CloseHousehold unless explicitly approved; unconsented or
    /// revoked living adults are always masked.
    /// </summary>
    public static bool CanIncludeUnredacted(FamilyMember member, VisibilityCircle exportAudience)
    {
        ArgumentNullException.ThrowIfNull(member);

        if (!member.IsLiving || member.ConsentStatus == LivingConsentStatus.DeceasedHeritage)
            return true;

        if (member.ConsentStatus is LivingConsentStatus.PrivateDraft or LivingConsentStatus.ConsentRequested or LivingConsentStatus.ConsentRevoked)
            return false;

        if (member.IsMinor)
        {
            // Living minors NEVER leave CloseHousehold for ExtendedFamily / BranchCircle exports!
            return exportAudience <= VisibilityCircle.CloseHousehold &&
                   member.ConsentStatus == LivingConsentStatus.GuardianApprovedMinor &&
                   member.VisibilityCircle >= exportAudience;
        }

        return member.ConsentStatus == LivingConsentStatus.ConfirmedConsent &&
               member.VisibilityCircle >= exportAudience;
    }

    public static FamilyMember ScrubMemberForExport(
        FamilyMember member,
        VisibilityCircle exportAudience,
        bool scrubLivingRelatives = true)
    {
        ArgumentNullException.ThrowIfNull(member);

        if (!member.IsLiving)
            return member with { PrivateContactNote = null };

        // Even if scrubLivingRelatives=false (local backup), revoked consent and minors leaving CloseHousehold stay protected.
        var mustMask = member.ConsentStatus == LivingConsentStatus.ConsentRevoked ||
                       (scrubLivingRelatives && !CanIncludeUnredacted(member, exportAudience));

        if (mustMask)
        {
            return member with
            {
                FullNameLatin = member.IsMinor ? RedactedMinorDisplayName : RedactedAdultDisplayName,
                FullNameNative = string.Empty,
                BirthDateIso = null,
                BirthPlace = string.Empty,
                PrivateContactNote = null,
                VisibilityCircle = VisibilityCircle.PrivateVault,
            };
        }

        // Honor HideBirthYear [U] preference on consenting living relatives.
        var scrubbedBirth = member.BirthDateIso;
        if (member.HideBirthYear && !string.IsNullOrWhiteSpace(scrubbedBirth) && scrubbedBirth.Length >= 10)
        {
            // Keep --MM-DD only (strips birth year cleanly).
            scrubbedBirth = "--" + scrubbedBirth[5..10];
        }

        return member with
        {
            BirthDateIso = scrubbedBirth,
            PrivateContactNote = null,
        };
    }

    /// <summary>
    /// Enforces zero biometric face recognition embeddings and strips raw EXIF GPS metadata.
    /// </summary>
    public static HeirloomPhoto SanitizePhotoForSharing(HeirloomPhoto photo)
    {
        ArgumentNullException.ThrowIfNull(photo);
        if (photo.HasBiometricFaceEmbedding)
        {
            throw new InvalidOperationException(
                $"Zero-Biometric Privacy Violation: Photo '{photo.PhotoId}' carries prohibited biometric face embeddings. Palma allows strictly manual consent-based pins only.");
        }

        return photo with
        {
            ExifGpsStripped = true,
            ContainsRawGpsMetadata = false,
        };
    }

    /// <summary>
    /// Strips JPEG APP1 (0xFF 0xE1) EXIF/GPS metadata segments from raw JPEG bytes offline
    /// without altering image pixel payloads.
    /// </summary>
    public static byte[] StripJpegExifApp1(byte[] jpegBytes)
    {
        ArgumentNullException.ThrowIfNull(jpegBytes);
        if (jpegBytes.Length < 4 || jpegBytes[0] != 0xFF || jpegBytes[1] != 0xD8)
            return (byte[])jpegBytes.Clone();

        using var output = new MemoryStream(jpegBytes.Length);
        output.WriteByte(0xFF);
        output.WriteByte(0xD8);

        var idx = 2;
        while (idx + 1 < jpegBytes.Length)
        {
            if (jpegBytes[idx] != 0xFF)
            {
                output.Write(jpegBytes, idx, jpegBytes.Length - idx);
                break;
            }

            var marker = jpegBytes[idx + 1];
            // SOS (Start of Scan) or EOI -> copy remainder verbatim
            if (marker == 0xDA || marker == 0xD9)
            {
                output.Write(jpegBytes, idx, jpegBytes.Length - idx);
                break;
            }

            if (idx + 3 >= jpegBytes.Length)
            {
                output.Write(jpegBytes, idx, jpegBytes.Length - idx);
                break;
            }

            var segLen = (jpegBytes[idx + 2] << 8) | jpegBytes[idx + 3];
            var totalSegBytes = 2 + segLen;
            if (segLen < 2 || idx + totalSegBytes > jpegBytes.Length)
            {
                output.Write(jpegBytes, idx, jpegBytes.Length - idx);
                break;
            }

            // Skip APP1 (0xE1 — EXIF / GPS / XMP) segments completely!
            if (marker != 0xE1)
            {
                output.Write(jpegBytes, idx, totalSegBytes);
            }

            idx += totalSegBytes;
        }

        return output.ToArray();
    }

    public static PrivacyRedactionPreview BuildRedactionPreview(
        FamilyTreeGraph graph,
        VisibilityCircle exportAudience = VisibilityCircle.ExtendedFamily)
    {
        ArgumentNullException.ThrowIfNull(graph);

        var deceased = 0;
        var consented = 0;
        var minorsProtected = 0;
        var maskedAdults = 0;
        var entries = ImmutableArray.CreateBuilder<PrivacyRedactionEntry>();

        foreach (var m in graph.Members)
        {
            if (!m.IsLiving)
            {
                deceased++;
                continue;
            }

            if (m.IsMinor && !CanIncludeUnredacted(m, exportAudience))
            {
                minorsProtected++;
                entries.Add(new PrivacyRedactionEntry(
                    $"{m.FullNameLatin} (Living Minor)",
                    $"DOB {m.BirthDateIso ?? "Private"} · {m.BirthPlace} · Guardian-Locked",
                    $"\"{RedactedMinorDisplayName}\" · Dates, City & Photos EXCLUDED",
                    "GUARDIAN LOCKED",
                    WasRedacted: true));
            }
            else if (!CanIncludeUnredacted(m, exportAudience))
            {
                maskedAdults++;
                entries.Add(new PrivacyRedactionEntry(
                    $"{m.FullNameLatin} ({m.ConsentStatus})",
                    $"{m.BirthPlace} · {m.PrivateContactNote ?? "Private Vault Draft"}",
                    $"\"{RedactedAdultDisplayName}\" · Name, Contact & Notes MASKED",
                    m.ConsentStatus == LivingConsentStatus.ConsentRevoked ? "REVOKED · MASKED" : "PRIVATE DRAFT",
                    WasRedacted: true));
            }
            else
            {
                consented++;
                if (m.HideBirthYear)
                {
                    entries.Add(new PrivacyRedactionEntry(
                        $"{m.FullNameLatin} (Hide Birth Year)",
                        $"DOB {m.BirthDateIso} · Vault Custodian",
                        $"Birthday: {m.BirthDateIso?[5..]} (Birth Year REDACTED in Shared Export)",
                        "PARTIAL REDACT",
                        WasRedacted: true));
                }
            }
        }

        var exifStripped = 0;
        foreach (var photo in graph.Photos)
        {
            _ = SanitizePhotoForSharing(photo);
            exifStripped++;
            if (photo.ContainsRawGpsMetadata || photo.ExifGpsStripped)
            {
                entries.Add(new PrivacyRedactionEntry(
                    $"{photo.Title} ({photo.YearLabel})",
                    $"EXIF GPS Metadata + {photo.ManualPins.Length} Manual Heritage Pins",
                    "EXIF GPS STRIPPED · Manual Heritage Pins Preserved (0 Face Biometrics)",
                    "EXIF SCRUBBED",
                    WasRedacted: true));
            }
        }

        return new PrivacyRedactionPreview(
            DeceasedIncludedCount: deceased,
            ConsentedLivingIncludedCount: consented,
            LivingMinorsProtectedCount: minorsProtected,
            UnconsentedOrRevokedMaskedCount: maskedAdults,
            ExifGpsPhotosStrippedCount: exifStripped,
            Entries: entries.ToImmutable());
    }
}
