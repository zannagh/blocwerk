// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>Instance administrators decide, version by version, what may be used for training.</summary>
public interface ITrainingReviewService
{
    Task<TrainingReviewCounts> CountsAsync(CancellationToken ct = default);

    /// <summary>The versions not yet decided, oldest first; with <paramref name="includeDecided"/> the decided ones too.</summary>
    Task<IReadOnlyList<TrainingReviewItem>> ListAsync(bool includeDecided = false, CancellationToken ct = default);

    /// <summary>The version's image.jpg, as it would be used (people painted grey); null when gone.</summary>
    Task<byte[]?> ImageAsync(Guid bundleId, CancellationToken ct = default);

    /// <summary>Lets this version into training. False when it is gone or withdrawn.</summary>
    Task<bool> ApproveAsync(Guid bundleId, CancellationToken ct = default);

    /// <summary>Keeps this version out of training; it can still be approved later.</summary>
    Task<bool> RejectAsync(Guid bundleId, CancellationToken ct = default);
}
