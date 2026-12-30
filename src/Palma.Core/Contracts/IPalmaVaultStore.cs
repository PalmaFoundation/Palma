// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using System.Collections.Immutable;
using Palma.Core.Domain;

namespace Palma.Core.Contracts;

/// <summary>
/// Encrypted local-first AES-256 SQLCipher family vault contract.
/// Works 100% offline with zero mandatory cloud dependency.
/// </summary>
public interface IPalmaVaultStore
{
    string DatabasePath { get; }

    Task InitializeAsync(CancellationToken ct = default);

    Task UpsertMemberAsync(FamilyMember member, CancellationToken ct = default);

    Task UpsertEdgeAsync(KinshipEdge edge, CancellationToken ct = default);

    Task UpsertVitalRecordAsync(VitalRecord record, CancellationToken ct = default);

    Task UpsertOralStoryAsync(OralStory story, CancellationToken ct = default);

    Task UpsertGatheringAsync(FamilyGathering gathering, CancellationToken ct = default);

    Task<FamilyTreeGraph> LoadFamilyGraphAsync(string familyTitle, string primaryPalma, CancellationToken ct = default);

    Task<ImmutableArray<CourtyardFeedItem>> SearchMemoriesAsync(string query, int limit = 25, CancellationToken ct = default);

    Task SaveAccessibilityProfileAsync(PalmaAccessibilityProfile profile, CancellationToken ct = default);

    Task<PalmaAccessibilityProfile?> LoadAccessibilityProfileAsync(CancellationToken ct = default);
}
