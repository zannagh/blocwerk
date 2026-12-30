// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Walls;

/// <summary>Training photos from a wall's panel photos, for the wall's owner, while the wall's switch is on.</summary>
public interface ITrainingWallPhotoService
{
    /// <summary>What to offer now; null when the switch is off, a look-over is still waiting, or the wall has no panel photos.</summary>
    Task<TrainingWallOffer?> OfferAsync(Guid wallId, CancellationToken ct = default);

    /// <summary>
    /// Makes a training photo from each panel photo that has none yet, and has the detector run on it. The owner still
    /// checks and confirms each one, and an administrator still decides. A second tap makes nothing more.
    /// </summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="generation">The offer's version; refused when the wall was updated since.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<TrainingWallPhotosResult> MakeAsync(Guid wallId, int generation, CancellationToken ct = default);
}
