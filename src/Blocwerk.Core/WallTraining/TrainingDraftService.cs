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

    private TrainingDraftWriter Writer() => new(dbContextFactory, gate, clock);

    public async Task<TrainingDraft?> GetAsync(Guid projectId, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var owner = await gate.OwnerAsync(db, ct);
        var project = await db.TrainingProjects.AsNoTracking()
            .OwnedBy(owner)
            .Where(p => p.Id == projectId)
            .Select(p => new { p.State, p.DraftJson, p.ProposalJson, p.ImageWidth, p.ImageHeight, p.EditStamp, p.DetectionState, p.DetectionError, p.DetectionAttempts })
            .FirstOrDefaultAsync(ct);
        if (project is null)
        {
            return null;
        }

        var enabled = await gate.MayWorkAsync(db, owner, ct) && await gate.HasReadNoticeAsync(db, owner, ct);
        var editable = enabled && project.State == TrainingProjectState.Draft && project.DetectionState is TrainingDetectionState.Done or TrainingDetectionState.Failed;
        var canRetry = editable && project.DetectionState == TrainingDetectionState.Failed && project.DetectionAttempts < TrainingDetectionRunner.MaxAttempts;
        var labels = TrainingLabels.Parse(project.DraftJson);
        var notChecked = TrainingUnchecked.Of(labels, TrainingLabels.Parse(project.ProposalJson), project.ImageWidth, project.ImageHeight);
        return new TrainingDraft(labels, project.EditStamp, project.DetectionState, project.DetectionError, editable, canRetry, notChecked);
    }

    public Task<TrainingSaveResult> SaveAsync(Guid projectId, int stamp, TrainingDraftChanges changes, CancellationToken ct = default)
    {
        var edited = TrainingDraftEdit.Validated(changes);
        return Writer().ChangeAsync(projectId, stamp, draft => TrainingDraftEdit.Apply(draft, edited, changes.Deleted), ct);
    }

    public Task<TrainingSaveResult> SaveAreasAsync(
        Guid projectId, int stamp, IReadOnlyList<TrainingArea> areas, bool wholeImageChecked, CancellationToken ct = default)
    {
        var valid = TrainingAreaRules.Validated(areas);
        return Writer().ChangeAsync(projectId, stamp, draft => draft with { Areas = valid, WholeImageChecked = wholeImageChecked }, ct);
    }

    public Task<TrainingSaveResult> SayRightAsync(Guid projectId, int stamp, Guid holdId, bool right, CancellationToken ct = default) =>
        Writer().ChangeAsync(projectId, stamp, draft => TrainingDraftEdit.SayRight(draft, holdId, right), ct);

    public async Task<bool> RetryDetectionAsync(Guid projectId, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var owner = await gate.EnabledOwnerAsync(db, ct);
        var changed = await db.TrainingProjects
            .OwnedBy(owner)
            .Where(p => p.Id == projectId && p.State == TrainingProjectState.Draft
                && p.DetectionState == TrainingDetectionState.Failed && p.DetectionAttempts < TrainingDetectionRunner.MaxAttempts)
            .ExecuteUpdateAsync(
                s => s.SetProperty(p => p.DetectionState, TrainingDetectionState.Pending).SetProperty(p => p.DetectionError, (string?)null),
                ct);
        if (changed == 1)
        {
            detections.Enqueue(projectId, owner.Id, owner.IsGuest);
        }

        return changed == 1;
    }
}
