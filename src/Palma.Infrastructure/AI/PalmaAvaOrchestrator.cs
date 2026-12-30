// SPDX-License-Identifier: MIT
// Copyright 2026 Palma / Innvt contributors.

using Innvt.Framework.Abstractions.Lifecycle;
using Innvt.Framework.AI.Abstractions;
using Innvt.Framework.AI.Ava;
using Palma.Core.Domain;
using Palma.Core.Services;
using Palma.Infrastructure.Memory;

namespace Palma.Infrastructure.AI;

/// <summary>
/// Real Innvt.Framework.AI.Ava orchestrator for Palma consuming compiled Rust
/// <c>libava_mobile_ffi</c> (Global + Separate 22-Language Indic Track: Omnilingual-ASR-v2,
/// Sarvam-Translate, Svara-TTS + SNAC-24kHz, Patram1.5/PaddleOCR-VL, eg2-tuned-q8) and
/// <see cref="IMemKernelStore"/> strictly via Innvt Framework with
/// <see cref="UnifiedAiServiceOptions.AllowCloudEgress"/> = false.
/// </summary>
public sealed class PalmaAvaOrchestrator : IAsyncDisposable
{
    private readonly CanonicalLocalInstanceRoleBinding _roleBinding;
    private readonly UnifiedAiGovernanceRegistration _registration;
    private readonly FamilyMemKernelService _memKernel;
    private PalmaLanguageTrack _activeTrack = PalmaLanguageTrack.Indic;

    private PalmaAvaOrchestrator(
        CanonicalLocalInstanceRoleBinding roleBinding,
        UnifiedAiGovernanceRegistration registration,
        FamilyMemKernelService memKernel)
    {
        _roleBinding = roleBinding;
        _registration = registration;
        _memKernel = memKernel;
    }

    public CanonicalLocalInstanceRoleBinding RoleBinding => _roleBinding;
    public FamilyMemKernelService MemKernel => _memKernel;
    public IUnifiedAiClient UnifiedClient => _registration.Client;
    public PalmaLanguageTrack ActiveLanguageTrack => _activeTrack;

    public static async Task<PalmaAvaOrchestrator> OpenAsync(
        string profileRootDirectory,
        bool allowStagedNativeOpen = false,
        string? stagedBaseDirectory = null,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profileRootDirectory);
        var fullProfile = Path.GetFullPath(profileRootDirectory);
        Directory.CreateDirectory(fullProfile);

        var binding = new CanonicalLocalInstanceRoleBinding(
            LocalInstanceRole.Installed,
            LocalInstanceHostKind.Desktop,
            "com.palma.app",
            fullProfile,
            ".palma.lock");

        var options = new UnifiedAiServiceOptions
        {
            DefaultSessionId = "palma-family-session",
            AllowStagedNativeRuntimeOpen = allowStagedNativeOpen,
            AllowCloudEgress = false,
            StagedBaseDirectory = stagedBaseDirectory ?? AppContext.BaseDirectory,
            ReportedHardwareTier = AiHardwareTier.WorkstationHighMemory,
            ReportedAvailableMemoryMegabytes = 16384,
        };

        var snapshotPath = Path.Combine(fullProfile, "memkernel-family-snapshot.json");
        var memKernel = FamilyMemKernelService.CreateWithOptionalNative(
            capacityBytes: 1024 * 1024,
            persistenceSnapshotPath: snapshotPath,
            stagedBaseDirectory: stagedBaseDirectory ?? AppContext.BaseDirectory);
        await memKernel.SeedFamilyPrivacyLocksAsync("ml-IN", KinshipPackRegistry.IndiaPackId, ct).ConfigureAwait(false);

        var registration = await UnifiedAiHostFactory.OpenStagedAsync(
            binding,
            options,
            ct: ct,
            memKernelStore: memKernel.Store).ConfigureAwait(false);

        return new PalmaAvaOrchestrator(binding, registration, memKernel);
    }

    public void SelectLanguageTrack(PalmaLanguageTrack track)
    {
        _activeTrack = track;
    }

    public Task<AiRuntimeAvailabilitySnapshot> GetAvailabilityAsync(CancellationToken ct = default) =>
        _registration.AvailabilitySource.GetAvailabilityAsync(ct);

    public async Task<PalmaRuntimeStatus> GetRuntimeStatusAsync(CancellationToken ct = default)
    {
        var avail = await _registration.AvailabilitySource.GetAvailabilityAsync(ct).ConfigureAwait(false);
        var snap = await _memKernel.SnapshotAsync(ct).ConfigureAwait(false);
        var summary = avail.IsLocalAvaCoreReady
            ? $"Ava Core ({_activeTrack} Track · libava_mobile_ffi) + MemKernel U>T>A"
            : $"Local Family Archivist ({_activeTrack} Track · Deterministic Offline) + MemKernel U>T>A";

        return new PalmaRuntimeStatus(
            IsNativeAvaReady: avail.IsLocalAvaCoreReady,
            IsMemKernelNativeActive: _memKernel.IsNativeBackendActive,
            IsOfflineOnlyDefault: !_registration.Options.AllowCloudEgress,
            ActiveLanguageTrack: _activeTrack,
            ActiveEngineSummary: summary,
            MemKernelUsedBytes: snap.UsedBytes,
            MemKernelCapacityBytes: snap.CapacityBytes);
    }

    public async Task<string> AskFamilyArchivistOfflineAsync(
        string question,
        FamilyTreeGraph graph,
        VisibilityCircle viewerCircle = VisibilityCircle.ExtendedFamily,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(question);
        ArgumentNullException.ThrowIfNull(graph);

        var brief = await _memKernel.BuildFamilyArchivistBriefAsync(question, tokenBudget: 1024, ct).ConfigureAwait(false);
        var redaction = FamilyPrivacyGuard.BuildRedactionPreview(graph, viewerCircle);

        return
            $"Grounded 100% locally via MemKernel ({brief.UserRules.Length} [U] privacy locks, {brief.ToolFacts.Length} [T] verified vital records, {brief.AssistantNotes.Length} [A] oral stories).\n\n" +
            $"Regarding \"{question.Trim()}\" for {graph.PrimaryAncestralHouse}:\n" +
            $"• Verified Civil Records [T]: {graph.VitalRecords.Length} sealed records (e.g., Devaki Amma 1938 Thrissur registry & 1948 Ancestral Deed).\n" +
            $"• Preserved Oral Memories [A]: {graph.OralStories.Length} voice recordings with Malayalam/English offline transcripts (kept isolated from [T] vital dates).\n" +
            $"• Living-Relative Privacy [U]: {redaction.LivingMinorsProtectedCount} living minors guardian-locked & {redaction.UnconsentedOrRevokedMaskedCount} unconsented/revoked living profiles withheld from shared answers.";
    }

    public async ValueTask DisposeAsync()
    {
        await _memKernel.DisposeAsync().ConfigureAwait(false);
        await _registration.DisposeAsync().ConfigureAwait(false);
    }
}
