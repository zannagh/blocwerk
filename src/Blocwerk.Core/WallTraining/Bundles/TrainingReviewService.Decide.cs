// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.WallTraining.Bundles;

public sealed partial class TrainingReviewService
{
    public async Task<TrainingDecision> DecideWaitingAsync(
        IReadOnlyList<Guid> bundleIds, bool approve, TrainingRejectReason? reason = null, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var admin = await gate.AdminAsync(db, ct);
        var at = Now();
        var asked = bundleIds.Distinct().ToList();
        var done = new List<Guid>();

        // All or none: a failure halfway would leave decisions nobody was told about and nobody could undo.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        foreach (var id in asked)
        {
            // Condition and write are one statement: a version decided, withdrawn or replaced meanwhile stays as it is.
            if (await WriteAsync(Waiting(db).Where(b => b.Id == id), approve, reason, at, admin.Id, ct) == 1)
            {
                done.Add(id);
            }
        }

        await transaction.CommitAsync(ct);
        done.ForEach(id => Log(id, approve ? "approved" : "kept out", admin.Id));

        return new TrainingDecision(at, approve, done, asked.Count - done.Count);
    }

    public async Task<int> UndoAsync(TrainingDecision decision, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var admin = await gate.AdminAsync(db, ct);
        var undone = 0;
        foreach (var id in decision.BundleIds)
        {
            var mine = db.TrainingBundles.Where(b => b.Id == id && b.WithdrawnAt == null);
            mine = decision.Approve
                ? mine.Where(b => b.ApprovedByUserId == admin.Id && b.ApprovedAt == decision.At)
                : mine.Where(b => b.RejectedByUserId == admin.Id && b.RejectedAt == decision.At);
            var changed = await mine.ExecuteUpdateAsync(
                s => s.SetProperty(b => b.ApprovedAt, (DateTimeOffset?)null)
                    .SetProperty(b => b.ApprovedByUserId, (Guid?)null)
                    .SetProperty(b => b.RejectedAt, (DateTimeOffset?)null)
                    .SetProperty(b => b.RejectedByUserId, (Guid?)null)
                    .SetProperty(b => b.RejectionReason, (TrainingRejectReason?)null),
                ct);
            if (changed == 1)
            {
                undone++;
                Log(id, "put back to waiting", admin.Id);
            }
        }

        return undone;
    }

    public Task<bool> ApproveAsync(Guid bundleId, DateTimeOffset? seen = null, CancellationToken ct = default) =>
        ChangeAsync(bundleId, approve: true, null, seen, ct);

    public Task<bool> RejectAsync(
        Guid bundleId, TrainingRejectReason? reason = null, DateTimeOffset? seen = null, CancellationToken ct = default) =>
        ChangeAsync(bundleId, approve: false, reason, seen, ct);

    private static Task<int> WriteAsync(
        IQueryable<TrainingBundle> bundles,
        bool approve,
        TrainingRejectReason? reason,
        DateTimeOffset now,
        Guid adminId,
        CancellationToken ct)
    {
        DateTimeOffset? at = now;
        Guid? by = adminId;
        var (approvedAt, approvedBy, rejectedAt, rejectedBy) = approve ? (at, by, (DateTimeOffset?)null, (Guid?)null) : (null, null, at, by);
        var why = approve ? null : reason;
        return bundles.ExecuteUpdateAsync(
            s => s.SetProperty(b => b.ApprovedAt, approvedAt)
                .SetProperty(b => b.ApprovedByUserId, approvedBy)
                .SetProperty(b => b.RejectedAt, rejectedAt)
                .SetProperty(b => b.RejectedByUserId, rejectedBy)
                .SetProperty(b => b.RejectionReason, why),
            ct);
    }

    private async Task<bool> ChangeAsync(
        Guid bundleId, bool approve, TrainingRejectReason? reason, DateTimeOffset? seen, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var admin = await gate.AdminAsync(db, ct);
        var bundle = db.TrainingBundles.Where(b => b.Id == bundleId && b.WithdrawnAt == null && b.File != string.Empty);
        if (seen is not null)
        {
            // Only the decision that was on screen is replaced, not a newer one of another administrator.
            bundle = bundle.Where(b => (b.ApprovedAt ?? b.RejectedAt) == seen);
        }

        var changed = await WriteAsync(bundle, approve, reason, Now(), admin.Id, ct) == 1;
        if (changed)
        {
            Log(bundleId, approve ? "approved" : "kept out", admin.Id);
        }

        return changed;
    }

    // To the microsecond, which the database keeps: an undo finds its own rows by this time.
    private DateTimeOffset Now()
    {
        var now = clock.GetUtcNow();
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
    }

    private void Log(Guid bundleId, string decision, Guid adminId) =>
        logger.LogInformation("Training bundle {BundleId} {Decision} by administrator {AdminId}.", bundleId, decision, adminId);
}
