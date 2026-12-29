// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>Where a training photo's merges and splits are kept until they are undone.</summary>
public interface ITrainingUndoSteps
{
    /// <summary>Keeps the labels as they were before a merge or split.</summary>
    void Add(Guid userId, Guid projectId, Guid batchId, int stamp, TrainingLabels before);

    /// <summary>The user's step of this project, taken out; null when there is none any more.</summary>
    TrainingUndoStep? Take(Guid userId, Guid projectId, Guid batchId);
}
