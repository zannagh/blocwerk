// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>The web page's steps: its own, all of them, for as long as the page lives.</summary>
public sealed class TrainingPageUndoSteps : ITrainingUndoSteps
{
    private readonly Dictionary<Guid, (Guid ProjectId, TrainingUndoStep Step)> byBatch = [];

    public void Add(Guid userId, Guid projectId, Guid batchId, int stamp, TrainingLabels before) =>
        byBatch[batchId] = (projectId, new TrainingUndoStep(batchId, stamp, before, default));

    public TrainingUndoStep? Take(Guid userId, Guid projectId, Guid batchId) =>
        byBatch.Remove(batchId, out var kept) && kept.ProjectId == projectId ? kept.Step : null;
}
