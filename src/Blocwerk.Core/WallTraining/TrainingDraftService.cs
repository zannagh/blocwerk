// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining;

public sealed class TrainingDraftService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    TrainingGate gate,
    ITrainingDetectionQueue detections,
    TimeProvider? time = null) : ITrainingDraftService
{
    private readonly TimeProvider clock = time ?? TimeProvider.System;

    public async Task<TrainingDraft?> GetAsync(Guid projectId, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var user = await gate.OwnerAsync(db);
        var project = await db.TrainingProjects.AsNoTracking()
            .Where(p => p.Id == projectId && p.OwnerUserId == user.Id)
            .Select(p => new { p.State, p.DraftJson, p.EditStamp, p.DetectionState, p.DetectionError, p.DetectionAttempts })
            .FirstOrDefaultAsync(ct);
        if (project is null)
        {
            return null;
        }

        var enabled = await db.TrainingAccesses.AnyAsync(a => a.UserId == user.Id, ct);
        var editable = enabled && project.State == TrainingProjectState.Draft && project.DetectionState is TrainingDetectionState.Done or TrainingDetectionState.Failed;
        var canRetry = editable && project.DetectionState == TrainingDetectionState.Failed && project.DetectionAttempts < TrainingDetectionRunner.MaxAttempts;
        return new TrainingDraft(TrainingLabels.Parse(project.DraftJson), project.EditStamp, project.DetectionState, project.DetectionError, editable, canRetry);
    }

    public async Task<TrainingSaveResult> SaveAsync(Guid projectId, int stamp, TrainingDraftChanges changes, CancellationToken ct = default)
    {
        var labels = TrainingDraftEdit.Validated(changes);
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var user = await gate.EnabledOwnerAsync(db, ct);
        var project = await db.TrainingProjects.AsNoTracking()
            .Where(p => p.Id == projectId && p.OwnerUserId == user.Id)
            .Select(p => new { p.State, p.DraftJson, p.EditStamp, p.DetectionState })
            .FirstOrDefaultAsync(ct);
        if (project is null || project.State != TrainingProjectState.Draft
            || project.DetectionState is TrainingDetectionState.Pending or TrainingDetectionState.Running)
        {
            return new TrainingSaveResult(TrainingSaveOutcome.NotFound, stamp);
        }

        // A refused save hands back the stamp it came with, never the newer one: a page that took the newer stamp would
        // overwrite the other page's labels with its next save. Only loading the newest labels gives the newer stamp.
        if (project.EditStamp != stamp)
        {
            return new TrainingSaveResult(TrainingSaveOutcome.Stale, stamp);
        }

        var draft = TrainingDraftEdit.Apply(TrainingLabels.Parse(project.DraftJson), labels, changes.Deleted).ToJson();
        var now = clock.GetUtcNow();

        // Written only if nobody saved in between: the stamp read above is the condition.
        var written = await db.TrainingProjects
            .Where(p => p.Id == projectId && p.OwnerUserId == user.Id && p.EditStamp == stamp && p.State == TrainingProjectState.Draft)
            .ExecuteUpdateAsync(
                s => s.SetProperty(p => p.DraftJson, draft).SetProperty(p => p.EditStamp, stamp + 1).SetProperty(p => p.UpdatedAt, now),
                ct);
        return written == 1
            ? new TrainingSaveResult(TrainingSaveOutcome.Saved, stamp + 1)
            : new TrainingSaveResult(TrainingSaveOutcome.Stale, stamp);
    }

    public async Task<bool> RetryDetectionAsync(Guid projectId, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var user = await gate.EnabledOwnerAsync(db, ct);
        var changed = await db.TrainingProjects
            .Where(p => p.Id == projectId && p.OwnerUserId == user.Id && p.State == TrainingProjectState.Draft
                && p.DetectionState == TrainingDetectionState.Failed && p.DetectionAttempts < TrainingDetectionRunner.MaxAttempts)
            .ExecuteUpdateAsync(
                s => s.SetProperty(p => p.DetectionState, TrainingDetectionState.Pending).SetProperty(p => p.DetectionError, (string?)null),
                ct);
        if (changed == 1)
        {
            detections.Enqueue(projectId, user.Id);
        }

        return changed == 1;
    }
}
