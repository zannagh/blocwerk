// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Runners;

/// <summary>What the waker is told each sweep about the installation's runners (<see cref="RunnerWakeFacts"/>).</summary>
public sealed partial class GpuJobQueue
{
    /// <summary>The bundle limit each runner sent with its last claim (it is not stored); unknown after a restart: no limit.</summary>
    private readonly ConcurrentDictionary<Guid, long?> bundleLimits = new();

    /// <summary>
    /// The installation runners' facts: when one that may take a waiting job of a waking kind last called (only such a call
    /// answers a wake); how many queued jobs of any kind, recognition included, one of them may take; and whether any of
    /// them holds a job. Scans go to them as the fallback; other jobs only on a wall they serve or that approved them, and
    /// for the deployment runner on every wall that did not opt out of it (as are its scans). A job
    /// the pick would not give the runner (over its bundle limit, one it failed lately, a scan its wall's own runner takes)
    /// does not keep it on.
    /// </summary>
    private async Task<RunnerWakeFacts> WakeFactsAsync(BlocwerkDbContext db, List<GpuJobKind> kinds, CancellationToken ct)
    {
        var runners = await InstallationRunners(db)
            .Select(r => new { r.Id, r.Capabilities, r.LastSeenAt, Deployment = r.Scope == RunnerScope.Deployment }).ToListAsync(ct);
        var ids = runners.Select(r => r.Id).ToList();
        var deployment = runners.Where(r => r.Deployment).Select(r => r.Id).ToHashSet();
        var optedOut = (await db.Walls.IgnoreQueryFilters().Where(w => w.DeploymentRunnerOptOut).Select(w => w.Id).ToListAsync(ct)).ToHashSet();
        var busy = await db.GpuJobs.AnyAsync(
                       j => (j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running) && j.ClaimedByRunnerId != null && ids.Contains(j.ClaimedByRunnerId.Value), ct)
                   || await db.RecognitionJobs.AnyAsync(
                       j => (j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running) && j.ClaimedByRunnerId != null && ids.Contains(j.ClaimedByRunnerId.Value), ct);
        var own = await Assignments(db).Where(rw => ids.Contains(rw.RunnerId)).Select(rw => new { rw.RunnerId, rw.WallId }).ToListAsync(ct);
        var approved = await Approvals(db).Where(a => ids.Contains(a.RunnerId)).Select(a => new { a.RunnerId, a.WallId }).ToListAsync(ct);
        var serves = own.Concat(approved).Select(s => (s.RunnerId, s.WallId)).ToHashSet();
        var queued = await db.GpuJobs.AsNoTracking().Where(j => j.Status == GpuJobStatus.Queued)
            .Select(j => new GpuJob
            {
                Id = j.Id, Kind = j.Kind, WallId = j.WallId, GeometryModelId = j.GeometryModelId, BundleBytes = j.BundleBytes,
                FailedRunnerIdsJson = j.FailedRunnerIdsJson, ClaimedAt = j.ClaimedAt, CreatedAt = j.CreatedAt,
                BundlePath = string.Empty, BundleSha256 = string.Empty, PreparedPath = string.Empty,
            })
            .ToListAsync(ct);
        var ownTakes = await OwnRunnerTakesAsync(db, queued, ct);

        var recognition = await db.RecognitionJobs.AsNoTracking().Where(j => j.Status == GpuJobStatus.Queued).Select(j => j.Kind).ToListAsync(ct);

        bool Able(Guid id, string? capabilities, GpuJob job) =>
            RunnerCapabilities.AllowsJob(capabilities, job)
            && (deployment.Contains(id)
                ? !optedOut.Contains(job.WallId)
                : job.Kind == GpuJobKind.ProcessScan || serves.Contains((id, job.WallId)));

        // Answering a wake needs only the ability; keeping the runner on needs a job the pick would give it now.
        bool MayTake(Guid id, string? capabilities, GpuJob job) =>
            Able(id, capabilities, job) && !ownTakes.Contains(job.Id)
            && !(bundleLimits.TryGetValue(id, out var limit) && job.BundleBytes > limit)
            && !(GpuJobFailedRunners.Contains(job, id) && Now - (job.ClaimedAt ?? job.CreatedAt) < LeaveToOthersFor);

        var waking = queued.Where(j => kinds.Contains(j.Kind)).ToList();
        var answering = waking.Count > 0
            ? runners.Where(r => waking.Any(j => Able(r.Id, r.Capabilities, j)))
            : runners.Where(r => kinds.Any(k => RunnerCapabilities.Allows(r.Capabilities, k)));
        var waiting = queued.Count(j => runners.Any(r => MayTake(r.Id, r.Capabilities, j)))
                      + recognition.Count(kind => runners.Any(r => RunnerCapabilities.Has(r.Capabilities, kind)));
        return new RunnerWakeFacts(answering.Max(r => r.LastSeenAt), waiting, busy);
    }

    /// <summary>The queued scans a wall's own runner takes now (it goes first: the installation's fallback waits).</summary>
    private async Task<HashSet<Guid>> OwnRunnerTakesAsync(BlocwerkDbContext db, List<GpuJob> queued, CancellationToken ct)
    {
        var takes = new HashSet<Guid>();
        foreach (var scan in queued.Where(j => j.Kind == GpuJobKind.ProcessScan))
        {
            if (await OwnScanRunnerAvailableAsync(db, scan, null, ct))
            {
                takes.Add(scan.Id);
            }
        }

        return takes;
    }
}
