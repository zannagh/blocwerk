// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// The one way a draft is changed: by its switched-on owner, while it is a draft and the detector is not running, and
/// only if nobody saved since the stamp the change was made from.
/// </summary>
public sealed class TrainingDraftWriter(IDbContextFactory<BlocwerkDbContext> dbContextFactory, TrainingGate gate, TimeProvider? time = null)
{
    private readonly TimeProvider clock = time ?? TimeProvider.System;

    /// <summary>Changes a draft's labels and saves them.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="stamp">The stamp the change was made from; null takes the current one (a change of its own).</param>
    /// <param name="change">The new labels from the saved ones.</param>
    /// <param name="ct">Cancels the save.</param>
    public async Task<TrainingSaveResult> ChangeAsync(Guid projectId, int? stamp, Func<TrainingLabels, TrainingLabels> change, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var owner = await gate.EnabledOwnerAsync(db, ct);
        var project = await db.TrainingProjects.AsNoTracking()
            .OwnedBy(owner)
            .Where(p => p.Id == projectId)
            .Select(p => new { p.State, p.DraftJson, p.EditStamp, p.DetectionState })
            .FirstOrDefaultAsync(ct);
        if (project is null || project.State != TrainingProjectState.Draft
            || project.DetectionState is TrainingDetectionState.Pending or TrainingDetectionState.Running)
        {
            return new TrainingSaveResult(TrainingSaveOutcome.NotFound, stamp ?? 0);
        }

        // A refused save hands back the stamp it came with, never the newer one: a page that took the newer stamp would
        // overwrite the other page's labels with its next save. Only loading the newest labels gives the newer stamp.
        var from = stamp ?? project.EditStamp;
        if (project.EditStamp != from)
        {
            return new TrainingSaveResult(TrainingSaveOutcome.Stale, from);
        }

        var draft = change(TrainingLabels.Parse(project.DraftJson)).ToJson();
        var now = clock.GetUtcNow();

        // Written only if nobody saved in between: the stamp read above is the condition.
        var written = await db.TrainingProjects
            .OwnedBy(owner)
            .Where(p => p.Id == projectId && p.EditStamp == from && p.State == TrainingProjectState.Draft)
            .ExecuteUpdateAsync(
                s => s.SetProperty(p => p.DraftJson, draft).SetProperty(p => p.EditStamp, from + 1).SetProperty(p => p.UpdatedAt, now),
                ct);
        return written == 1
            ? new TrainingSaveResult(TrainingSaveOutcome.Saved, from + 1)
            : new TrainingSaveResult(TrainingSaveOutcome.Stale, from);
    }

    /// <summary>The caller's id, as the writes check it.</summary>
    public async Task<Guid> OwnerIdAsync(CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        return (await gate.OwnerAsync(db, ct)).Id;
    }

    /// <summary>
    /// The saved labels, the photo's width over height and the ids of the proposed holds, for reading only; null when
    /// not the caller's.
    /// </summary>
    public async Task<(TrainingLabels Labels, double Aspect, IReadOnlySet<Guid> Proposed)?> ReadAsync(Guid projectId, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var owner = await gate.OwnerAsync(db, ct);
        var row = await db.TrainingProjects.AsNoTracking()
            .OwnedBy(owner)
            .Where(p => p.Id == projectId)
            .Select(p => new { p.DraftJson, p.ProposalJson, p.ImageWidth, p.ImageHeight })
            .FirstOrDefaultAsync(ct);
        if (row is null)
        {
            return null;
        }

        var aspect = row.ImageHeight > 0 ? (double)row.ImageWidth / row.ImageHeight : 4.0 / 3.0;
        return (TrainingLabels.Parse(row.DraftJson), aspect, TrainingLabels.Parse(row.ProposalJson).Holds.Select(h => h.Id).ToHashSet());
    }
}
