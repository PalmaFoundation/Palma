// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using System.Collections.Immutable;
using System.Reflection;
using System.Text.Json;
using Palma.Core.Domain;

namespace Palma.Core.Services;

/// <summary>
/// Loads declarative Indian 22-Language &amp; Global GEDCOM 7.0 kinship packs from embedded resources.
/// Keeps Palma.Core.Domain cleanly decoupled from hardcoded regional dictionaries.
/// </summary>
public sealed class KinshipPackRegistry
{
    public const string IndiaPackId = "in-22-languages-v1";
    public const string GlobalPackId = "global-gedcom7-v1";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly Dictionary<string, KinshipPack> _packs = new(StringComparer.OrdinalIgnoreCase);

    public KinshipPackRegistry()
    {
        LoadEmbeddedPack("Palma.Core.Packs.in-22-languages-v1.json");
        LoadEmbeddedPack("Palma.Core.Packs.global-gedcom7-v1.json");
    }

    public IReadOnlyCollection<KinshipPack> AllPacks => _packs.Values;

    public KinshipPack GetIndiaPack() => GetPack(IndiaPackId);

    public KinshipPack GetGlobalPack() => GetPack(GlobalPackId);

    public KinshipPack GetPack(string packId)
    {
        if (!string.IsNullOrWhiteSpace(packId) && _packs.TryGetValue(packId, out var pack))
            return pack;

        return _packs[IndiaPackId];
    }

    public KinshipTitleRule? LookupRule(string languageCode, string kinshipCode, string? preferredPackId = null)
    {
        if (string.IsNullOrWhiteSpace(kinshipCode))
            return null;

        var primaryPack = GetPack(preferredPackId ?? IndiaPackId);
        if (TryLookupInPack(primaryPack, languageCode, kinshipCode, out var hit))
            return hit;

        foreach (var pack in _packs.Values)
        {
            if (TryLookupInPack(pack, languageCode, kinshipCode, out hit))
                return hit;
        }

        // Fall back to Global English rule for the exact kinship code.
        if (TryLookupInPack(GetGlobalPack(), "en-US", kinshipCode, out hit))
            return hit;

        return null;
    }

    private static bool TryLookupInPack(
        KinshipPack pack,
        string languageCode,
        string kinshipCode,
        out KinshipTitleRule? rule)
    {
        rule = null;
        if (pack.KinshipRules.TryGetValue(languageCode, out var langRules))
        {
            if (langRules.TryGetValue(kinshipCode, out var direct))
            {
                rule = direct;
                return true;
            }

            // Strip seniority suffix (+/-) if specific seniority variant is absent in this language.
            var stripped = kinshipCode.TrimEnd('+', '-');
            if (!string.Equals(stripped, kinshipCode, StringComparison.Ordinal) &&
                langRules.TryGetValue(stripped, out var generic))
            {
                rule = generic;
                return true;
            }
        }

        return false;
    }

    private void LoadEmbeddedPack(string resourceName)
    {
        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded kinship pack resource '{resourceName}' was not found.");
        var dto = JsonSerializer.Deserialize<KinshipPackDto>(stream, JsonOptions)
            ?? throw new InvalidDataException($"Kinship pack resource '{resourceName}' could not be deserialized.");

        var rules = new Dictionary<string, IReadOnlyDictionary<string, KinshipTitleRule>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (lang, map) in dto.KinshipRules)
        {
            rules[lang] = new Dictionary<string, KinshipTitleRule>(map, StringComparer.OrdinalIgnoreCase);
        }

        var pack = new KinshipPack(
            SchemaVersion: dto.SchemaVersion,
            PackId: dto.PackId,
            DisplayName: dto.DisplayName,
            LineageModes: dto.LineageModes.ToImmutableArray(),
            DefaultFestivals: dto.DefaultFestivals.ToImmutableArray(),
            Languages: dto.Languages.ToImmutableArray(),
            KinshipRules: rules);

        _packs[pack.PackId] = pack;
    }

    private sealed record KinshipPackDto(
        string SchemaVersion,
        string PackId,
        string DisplayName,
        List<string> LineageModes,
        List<string> DefaultFestivals,
        List<KinshipLanguageDescriptor> Languages,
        Dictionary<string, Dictionary<string, KinshipTitleRule>> KinshipRules);
}
