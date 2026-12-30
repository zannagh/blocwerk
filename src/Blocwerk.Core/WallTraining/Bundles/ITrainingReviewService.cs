// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>Instance administrators decide, version by version, what may be used for training.</summary>
public interface ITrainingReviewService
{
    Task<TrainingReviewCounts> CountsAsync(CancellationToken ct = default);

    /// <summary>
    /// The versions waiting for a decision, oldest first: undecided and not replaced by a newer one. With
    /// <paramref name="decided"/> the decided ones instead, newest first and without their outlines.
    /// </summary>
    Task<IReadOnlyList<TrainingReviewItem>> ListAsync(bool decided = false, CancellationToken ct = default);

    /// <summary>The version's image.jpg, as it would be used (people painted grey); null when gone.</summary>
    Task<byte[]?> ImageAsync(Guid bundleId, CancellationToken ct = default);

    /// <summary>A small copy of that image for the grid and the decided list; null when gone.</summary>
    Task<byte[]?> ThumbnailAsync(Guid bundleId, CancellationToken ct = default);

    /// <summary>
    /// Decides versions that are still waiting, each recorded on its own. One that was decided, withdrawn or replaced by
    /// a newer version meanwhile is left alone and counted as skipped.
    /// </summary>
    Task<TrainingDecision> DecideWaitingAsync(
        IReadOnlyList<Guid> bundleIds, bool approve, TrainingRejectReason? reason = null, CancellationToken ct = default);

    /// <summary>Puts back to waiting what that decision changed and nobody has changed since. Returns how many.</summary>
    Task<int> UndoAsync(TrainingDecision decision, CancellationToken ct = default);

    /// <summary>
    /// Lets this version into training, decided before or not. False when it is gone or withdrawn, or when
    /// <paramref name="seen"/> is given and it was decided anew since then.
    /// </summary>
    Task<bool> ApproveAsync(Guid bundleId, DateTimeOffset? seen = null, CancellationToken ct = default);

    /// <summary>Keeps this version out of training; it can still be approved later.</summary>
    Task<bool> RejectAsync(
        Guid bundleId, TrainingRejectReason? reason = null, DateTimeOffset? seen = null, CancellationToken ct = default);
}
