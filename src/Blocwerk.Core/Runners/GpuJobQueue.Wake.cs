// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Runners;

/// <summary>
/// Waking the installation's scan computer (<see cref="IRunnerWaker"/>): a queued job of a waking kind that no runner online
/// may take, whose wall's own runners cannot take it either, asks for one wake for the installation; its waiting line then
/// says the computer is starting, or that it did not start. Without a waker (or with waking off) nothing here changes a line.
/// </summary>
public sealed partial class GpuJobQueue
{
    /// <summary>An installation runner is worth waking only when it called within this time.</summary>
    internal static readonly TimeSpan WakeSeenWithin = TimeSpan.FromDays(30);

    /// <summary>The job kinds that wake (none without a waker).</summary>
    private List<GpuJobKind> WakingKinds => waker is null ? [] : Enum.GetValues<GpuJobKind>().Where(waker.Wakes).ToList();

    /// <summary>
    /// The waiting line of a scan job no runner online may take, when it wakes the scan computer: asks for the wake and says
    /// it is starting, or (after a failed wake) that it did not start, with one push to the uploader. Null: no wake for it.
    /// </summary>
    private async Task<string?> WakeStageAsync(BlocwerkDbContext db, GpuJob job, CancellationToken ct)
    {
        if (waker is null || !waker.Wakes(job.Kind) || !await InstallationSeenAsync(db, c => RunnerCapabilities.AllowsJob(c, job), ct))
        {
            return null;
        }

        var status = await waker.StatusAsync(ct);
        if (status.Phase == RunnerWakePhase.Ready)
        {
            var kinds = WakingKinds;
            var jobs = await db.GpuJobs.CountAsync(j => j.Status == GpuJobStatus.Queued && kinds.Contains(j.Kind), ct);
            await waker.WakeAsync(jobs, RunnerCapabilities.KindName(job.Kind), ct);
            status = await waker.StatusAsync(ct);
        }

        if (status.Phase == RunnerWakePhase.CoolingDown)
        {
            await NotifyNoRunnerOnceAsync(db, job, false, ct, wakeFailed: true);
        }

        return RunnerWakeTexts.WaitingLine(status, Now);
    }

    /// <summary>Whether the "no runner online" notice of a wall's scan becomes "it will be switched on".</summary>
    private async Task<bool> WillWakeAsync(BlocwerkDbContext db, bool isCreate, CancellationToken ct) =>
        waker is not null && waker.Wakes(GpuJobKind.ProcessScan)
        && (await waker.StatusAsync(ct)).WillWake
        && await InstallationSeenAsync(
            db, c => RunnerCapabilities.Allows(c, GpuJobKind.ProcessScan) && (!isCreate || RunnerCapabilities.Has(c, RunnerCapabilities.ProcessScanCreate)), ct);

    /// <summary>Whether an installation runner that <paramref name="able"/> accepts called within <see cref="WakeSeenWithin"/>.</summary>
    private async Task<bool> InstallationSeenAsync(BlocwerkDbContext db, Func<string?, bool> able, CancellationToken ct)
    {
        var since = Now - WakeSeenWithin;
        var capabilities = await InstallationRunners(db).Where(r => r.LastSeenAt >= since).Select(r => r.Capabilities).ToListAsync(ct);
        return capabilities.Any(able);
    }

    /// <summary>Tells the waker, once per sweep, what the installation's scan computer is doing (it releases an idle woken one).</summary>
    private async Task SweepWakeAsync(BlocwerkDbContext db, CancellationToken ct)
    {
        var kinds = WakingKinds;
        if (waker is null || kinds.Count == 0)
        {
            return;
        }

        var runners = (await InstallationRunners(db).Select(r => new { r.Id, r.Capabilities, r.LastSeenAt }).ToListAsync(ct))
            .Where(r => kinds.Any(k => RunnerCapabilities.Allows(r.Capabilities, k))).ToList();
        var ids = runners.Select(r => r.Id).ToList();
        var busy = await db.GpuJobs.AnyAsync(
                       j => (j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running) && j.ClaimedByRunnerId != null && ids.Contains(j.ClaimedByRunnerId.Value), ct)
                   || await db.RecognitionJobs.AnyAsync(
                       j => (j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running) && j.ClaimedByRunnerId != null && ids.Contains(j.ClaimedByRunnerId.Value), ct);
        var queued = await db.GpuJobs.AsNoTracking().Where(j => j.Status == GpuJobStatus.Queued && kinds.Contains(j.Kind)).ToListAsync(ct);
        var waiting = queued.Count(j => runners.Any(r => RunnerCapabilities.AllowsJob(r.Capabilities, j)));
        await waker.SweepAsync(new RunnerWakeFacts(runners.Max(r => r.LastSeenAt), waiting, busy), ct);
    }
}
