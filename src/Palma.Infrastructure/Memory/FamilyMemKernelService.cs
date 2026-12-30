// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using System.Collections.Immutable;
using Innvt.Framework.AI.Abstractions;
using Innvt.Framework.AI.Ava;
using Palma.Core.Domain;

namespace Palma.Infrastructure.Memory;

/// <summary>
/// Palma's Family Provenance &amp; Privacy Memory layer backed strictly by Innvt Framework's
/// <see cref="IMemKernelStore"/> (<see cref="AvaMemKernelStore"/>). Enforces <c>U &gt; T &gt; A</c>
/// trust isolation so anecdotal oral family stories (<c>[A]</c>) can never overwrite verified
/// civil/vital records (<c>[T]</c>) or weaken living-relative &amp; minor privacy locks (<c>[U]</c>).
/// </summary>
public sealed class FamilyMemKernelService : IAsyncDisposable
{
    public const string LivingRelativePolicyKey = "family.rule.living_relative_privacy";
    public const string MinorGuardianLockKey = "family.rule.minor_guardian_lock";
    public const string LanguageKinshipRuleKey = "family.rule.language_kinship";

    private readonly IMemKernelStore _store;

    public FamilyMemKernelService(IMemKernelStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
    }

    public static FamilyMemKernelService CreateDefault(
        int capacityBytes = 512 * 1024,
        string? persistenceSnapshotPath = null)
    {
        var config = new MemKernelStoreConfig(
            CapacityBytes: capacityBytes,
            PersistenceSnapshotPath: persistenceSnapshotPath,
            Namespace: "palma.family",
            EnforceStrictTrustPrecedence: true);
        return new FamilyMemKernelService(AvaMemKernelStore.CreateInMemory(config));
    }

    /// <summary>
    /// Opens a MemKernel store preferring live native Rust <c>ava_memkernel_*</c> C-ABI exports
    /// from staged <c>libava_mobile_ffi</c> via <see cref="AvaMemKernelStore.CreateWithOptionalNative"/>.
    /// </summary>
    public static FamilyMemKernelService CreateWithOptionalNative(
        int capacityBytes = 512 * 1024,
        string? persistenceSnapshotPath = null,
        string? stagedBaseDirectory = null)
    {
        var config = new MemKernelStoreConfig(
            CapacityBytes: capacityBytes,
            PersistenceSnapshotPath: persistenceSnapshotPath,
            Namespace: "palma.family",
            EnforceStrictTrustPrecedence: true);

        IAvaMemKernelNativeApi? nativeApi = null;
        if (AvaNativeLibraryApi.TryLoadDefault(out var lib, out _, stagedBaseDirectory) &&
            lib.TryCreateMemKernelNativeApi(out var mkApi))
        {
            nativeApi = mkApi;
        }

        return new FamilyMemKernelService(AvaMemKernelStore.CreateWithOptionalNative(nativeApi, config));
    }

    public IMemKernelStore Store => _store;

    public bool IsNativeBackendActive => _store.IsNativeBackendActive;

    public async Task SeedFamilyPrivacyLocksAsync(
        string languageCode,
        string kinshipPackId,
        CancellationToken ct = default)
    {
        await _store.UpsertFactAsync(new MemKernelFact(
            Key: LivingRelativePolicyKey,
            Value: "Living relatives require explicit consent before leaving PrivateVault. Revoked profiles mask as 'Living Relative (Private)'. Zero biometric face indexing.",
            TrustRing: MemKernelTrustRing.User,
            Zone: MemKernelZone.Identity,
            SourceId: "palma:privacy-charter:v1",
            Tags: ImmutableArray.Create("privacy", "consent", "living-relative")), ct).ConfigureAwait(false);

        await _store.UpsertFactAsync(new MemKernelFact(
            Key: MinorGuardianLockKey,
            Value: "Living minors (<18) remain guardian-locked to CloseHousehold with EXIF GPS auto-stripped and never enter unconsented extended exports.",
            TrustRing: MemKernelTrustRing.User,
            Zone: MemKernelZone.Identity,
            SourceId: "palma:minor-lock:v1",
            Tags: ImmutableArray.Create("minor", "guardian", "privacy")), ct).ConfigureAwait(false);

        await _store.UpsertFactAsync(new MemKernelFact(
            Key: LanguageKinshipRuleKey,
            Value: $"{languageCode} | {kinshipPackId}",
            TrustRing: MemKernelTrustRing.User,
            Zone: MemKernelZone.Identity,
            SourceId: "palma:preferences",
            Tags: ImmutableArray.Create("language", "kinship", "indic")), ct).ConfigureAwait(false);
    }

    public Task<MemKernelUpsertResult> RecordLivingConsentLockAsync(
        string memberId,
        LivingConsentStatus status,
        VisibilityCircle circleCeiling,
        bool isMinor,
        CancellationToken ct = default) =>
        _store.UpsertFactAsync(new MemKernelFact(
            Key: $"family.consent.{memberId}",
            Value: $"status={status}; circle={circleCeiling}; minor={isMinor}",
            TrustRing: MemKernelTrustRing.User,
            Zone: MemKernelZone.Identity,
            SourceId: $"consent-ledger:{memberId}",
            Tags: ImmutableArray.Create("consent", "ring-u", memberId)), ct);

    public Task<MemKernelUpsertResult> RecordVerifiedVitalFactAsync(
        string key,
        string verifiedSummary,
        string citationAndSha256,
        CancellationToken ct = default) =>
        _store.UpsertFactAsync(new MemKernelFact(
            Key: key,
            Value: verifiedSummary,
            TrustRing: MemKernelTrustRing.Tool,
            Zone: MemKernelZone.VerifiedFacts,
            SourceId: citationAndSha256,
            Tags: ImmutableArray.Create("vital-record", "verified", "ring-t")), ct);

    public Task<MemKernelUpsertResult> RecordOralStoryMemoryAsync(
        string key,
        string oralExcerpt,
        string storytellerAttribution,
        CancellationToken ct = default) =>
        _store.UpsertFactAsync(new MemKernelFact(
            Key: key,
            Value: oralExcerpt,
            TrustRing: MemKernelTrustRing.Assistant,
            Zone: MemKernelZone.WorkingContext,
            SourceId: storytellerAttribution,
            Tags: ImmutableArray.Create("oral-story", "folklore", "ring-a")), ct);

    public Task<MemKernelSubagentBrief> BuildFamilyArchivistBriefAsync(
        string questionOrTask,
        int tokenBudget = 1200,
        CancellationToken ct = default) =>
        _store.BuildSubagentBriefAsync(questionOrTask, tokenBudget, ct);

    public Task<MemKernelIngestResult> IngestStoryReportAsync(
        string task,
        string report,
        FamilyTrustRing trustRing,
        CancellationToken ct = default) =>
        _store.IngestSubagentReportAsync(task, report, MapTrustRing(trustRing), ct);

    public Task<MemKernelSnapshot> SnapshotAsync(CancellationToken ct = default) =>
        _store.SnapshotAsync(ct);

    public static MemKernelTrustRing MapTrustRing(FamilyTrustRing ring) => ring switch
    {
        FamilyTrustRing.UserPrivacyLock => MemKernelTrustRing.User,
        FamilyTrustRing.VerifiedVitalRecord => MemKernelTrustRing.Tool,
        _ => MemKernelTrustRing.Assistant,
    };

    public ValueTask DisposeAsync() => _store.DisposeAsync();
}
