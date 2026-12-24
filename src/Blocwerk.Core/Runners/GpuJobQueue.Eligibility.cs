// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Runners;

/// <summary>
/// Who may train what, in one place: checked when a runner authenticates, when it claims, and again on every
/// job-scoped call (bundle, progress, result), so a revoke, a lost admin right, a withdrawn approval or a banned owner
/// takes effect at the runner's next call, not only at its next claim.
/// </summary>
public sealed partial class GpuJobQueue
{
    /// <summary>
    /// Runners that may act at all: not revoked, and the owner is a live account (not deleted/anonymised, not the
    /// Ghost, not locked out, not suspended); the instance and deployment runners have no owner. Runner tokens do not pass the API key
    /// handler, so this is where a suspension reaches them.
    /// </summary>
    internal IQueryable<GpuRunner> ActiveRunners(BlocwerkDbContext db)
    {
        var now = Now;
        return db.GpuRunners.Where(r => r.RevokedAt == null
            && (r.Scope != RunnerScope.Owned
                || (r.OwnerUserId != GhostUser.Id
                    && db.Users.IgnoreQueryFilters().Any(u => u.Id == r.OwnerUserId && u.DeletedAt == null && u.SuspendedAt == null
                                                               && (u.LockoutUntil == null || u.LockoutUntil <= now)))));
    }

    /// <summary>
    /// The runner-to-wall assignments that count: the runner is active and its owner still administers the wall
    /// (owner, admin member or admin of the wall's gym). A runner kept on a wall its owner lost admin rights to never sees that wall's photos.
    /// </summary>
    internal IQueryable<GpuRunnerWall> Assignments(BlocwerkDbContext db)
    {
        var active = ActiveRunners(db);
        return db.GpuRunnerWalls.Where(rw => active.Any(r => r.Id == rw.RunnerId)
            && (db.Walls.IgnoreQueryFilters().Any(w => w.Id == rw.WallId && w.Kind == WallKind.Board && (w.OwnerId == rw.Runner.OwnerUserId
                    || db.GymMembers.IgnoreQueryFilters().Any(g => g.GymId == w.GymId && g.UserId == rw.Runner.OwnerUserId && g.Role == GymRole.Admin)))
                || db.WallMembers.Any(m => m.WallId == rw.WallId && m.UserId == rw.Runner.OwnerUserId && m.Role == WallRole.Admin)));
    }

    /// <summary>
    /// The approvals that count: the runner is active and (still) shared by a site admin, and the wall admin who
    /// approved it still administers the wall.
    /// </summary>
    internal IQueryable<GpuRunnerApproval> Approvals(BlocwerkDbContext db)
    {
        var active = ActiveRunners(db);
        return db.GpuRunnerApprovals.Where(a => a.Runner.SharedWithOtherWalls && active.Any(r => r.Id == a.RunnerId)
            && (db.Walls.IgnoreQueryFilters().Any(w => w.Id == a.WallId && w.Kind == WallKind.Board && (w.OwnerId == a.ApprovedByUserId
                    || db.GymMembers.IgnoreQueryFilters().Any(g => g.GymId == w.GymId && g.UserId == a.ApprovedByUserId && g.Role == GymRole.Admin)))
                || db.WallMembers.Any(m => m.WallId == a.WallId && m.UserId == a.ApprovedByUserId && m.Role == WallRole.Admin)));
    }

    /// <summary>The walls the deployment runner serves: every wall whose admins did not opt it out.</summary>
    internal static IQueryable<Guid> DeploymentServedWalls(BlocwerkDbContext db) =>
        db.Walls.IgnoreQueryFilters().OnlyBoards().Where(w => !w.DeploymentRunnerOptOut).Select(w => w.Id);

    /// <summary>
    /// Every runner that serves a wall, one row per (wall, runner): the wall's own runners (<see cref="Assignments"/>),
    /// the shared ones its admin approved (<see cref="Approvals"/>), and the deployment runner unless the wall opted out.
    /// The one rule behind every "may this runner work for this wall" question but the scans' (<see cref="ScanRunnerRule"/>).
    /// </summary>
    internal IQueryable<ServingRunner> ServingRunners(BlocwerkDbContext db)
    {
        var assignments = Assignments(db);
        var approvals = Approvals(db);
        return from w in db.Walls.IgnoreQueryFilters().OnlyBoards()
               from r in ActiveRunners(db)
               where assignments.Any(rw => rw.RunnerId == r.Id && rw.WallId == w.Id)
                     || approvals.Any(a => a.RunnerId == r.Id && a.WallId == w.Id)
                     || (r.Scope == RunnerScope.Deployment && !w.DeploymentRunnerOptOut)
               select new ServingRunner { WallId = w.Id, Runner = r };
    }

    /// <summary>The runners that serve <paramref name="wallId"/> (<see cref="ServingRunners(BlocwerkDbContext)"/>).</summary>
    internal IQueryable<GpuRunner> ServingRunners(BlocwerkDbContext db, Guid wallId) =>
        ServingRunners(db).Where(s => s.WallId == wallId).Select(s => s.Runner);

    /// <summary>Whether the runner may (still) train a job of this wall (<see cref="ServingRunners(BlocwerkDbContext, Guid)"/>).</summary>
    internal Task<bool> MayServeAsync(BlocwerkDbContext db, Guid runnerId, Guid wallId, CancellationToken ct) =>
        ServingRunners(db, wallId).AnyAsync(r => r.Id == runnerId, ct);

    /// <summary>
    /// Re-checks a held job's eligibility; when it is lost, the claim goes back to the queue (free: the runner did
    /// nothing wrong) and the runner is told the job is gone.
    /// </summary>
    private async Task<bool> StillEligibleAsync(BlocwerkDbContext db, GpuRunner runner, GpuJob job, CancellationToken ct)
    {
        var may = job.Kind == GpuJobKind.ProcessScan
            ? ScanRunnerRule.MayHold(await ScanRoleAsync(db, runner.Id, job.WallId, ct))
            : await MayServeAsync(db, runner.Id, job.WallId, ct);
        if (may)
        {
            return true;
        }

        logger.LogWarning(
            "Runner {RunnerId} ({Name}) may no longer train wall {WallId}; GPU job {JobId} goes back to the queue",
            runner.Id, runner.Name, job.WallId, job.Id);
        await ReleaseAsync(db, job, ReleaseKind.Free, "the 3D runner may no longer train this wall", ct);
        return false;
    }
}
