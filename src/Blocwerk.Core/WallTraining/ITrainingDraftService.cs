// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>The labels of the caller's own training projects. Another user's project reads as not found.</summary>
public interface ITrainingDraftService
{
    Task<TrainingDraft?> GetAsync(Guid projectId, CancellationToken ct = default);

    /// <summary>Applies one editor save, unless the draft was saved since <paramref name="stamp"/>.</summary>
    Task<TrainingSaveResult> SaveAsync(Guid projectId, int stamp, TrainingDraftChanges changes, CancellationToken ct = default);

    /// <summary>Replaces the areas and the "whole image checked" statement, unless the draft was saved since <paramref name="stamp"/>.</summary>
    Task<TrainingSaveResult> SaveAreasAsync(Guid projectId, int stamp, IReadOnlyList<TrainingArea> areas, bool wholeImageChecked, CancellationToken ct = default);

    /// <summary>
    /// Says that a hold is right as it is, or takes that back, unless the draft was saved since <paramref name="stamp"/>.
    /// </summary>
    Task<TrainingSaveResult> SayRightAsync(Guid projectId, int stamp, Guid holdId, bool right, CancellationToken ct = default);

    /// <summary>Queues detection again after it failed.</summary>
    Task<bool> RetryDetectionAsync(Guid projectId, CancellationToken ct = default);
}
