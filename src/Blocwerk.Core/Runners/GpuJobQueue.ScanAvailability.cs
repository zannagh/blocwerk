// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Runners;

/// <summary>The up-front question "can a runner process this wall's scan now?", by the same rules as the claim and the waiting line.</summary>
public sealed partial class GpuJobQueue
{
    /// <summary>
    /// Whether a runner of the wall's scans (its own, and the installation's fallback: <see cref="ScanRunnerRule"/>) is online
    /// to take a scan that <paramref name="isCreate"/>s the wall's first model or updates its model.
    /// </summary>
    public async Task<ScanRunnerAvailability> ScanRunnerAvailabilityAsync(BlocwerkDbContext db, Guid wallId, bool isCreate, CancellationToken ct)
    {
        var online = Now - options.OnlineWindow;
        var facts = await ScanRunnerFactsAsync(db, wallId, ct);
        var availability = ScanRunnerAvailability.Evaluate(facts, isCreate, online);

        // None online that can take it (a paused or unable deployment runner does not count), but the installation's scan
        // computer will be switched on: waking is on and not cooling down, and one that could take the scan called within WakeSeenWithin.
        var forWake = ScanRunnerAvailability.Evaluate(await ForWakeAsync(db, facts, ScanAble(isCreate), ct), isCreate, online);
        return forWake.Reason == ScanRunnerNoneReason.NoRunner && await WillWakeAsync(db, isCreate, ct)
            ? ScanRunnerAvailability.WillWake(forWake.LastSeenAt)
            : availability;
    }

    /// <summary>The wall's own runners and the installation's, with what <see cref="ScanRunnerAvailability.Evaluate"/> needs.</summary>
    private async Task<List<ScanRunnerFacts>> ScanRunnerFactsAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        var own = Assignments(db).Where(rw => rw.WallId == wallId).Select(rw => rw.Runner);
        var facts = await own.Union(ScanFallbackRunners(db, wallId))
            .Select(r => new ScanRunnerFacts(r.Id, r.Capabilities, r.Paused == true, r.LastSeenAt, false)).ToListAsync(ct);
        var ids = facts.Select(f => f.Id).ToList();
        var busy = await db.GpuJobs
            .Where(j => (j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running) && j.ClaimedByRunnerId != null && ids.Contains(j.ClaimedByRunnerId.Value))
            .Select(j => j.ClaimedByRunnerId!.Value).Distinct().ToListAsync(ct);

        // A runner holds one job at a time, a recognition job included (RunnerClaimDispatcher).
        busy.AddRange(await db.RecognitionJobs
            .Where(j => (j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running) && j.ClaimedByRunnerId != null && ids.Contains(j.ClaimedByRunnerId.Value))
            .Select(j => j.ClaimedByRunnerId!.Value).Distinct().ToListAsync(ct));
        return facts.Select(f => busy.Contains(f.Id) ? f with { Busy = true } : f).ToList();
    }
}
