// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Walls;

/// <summary>What one tap did.</summary>
/// <param name="Made">The new training photos: drafts, waiting for the detector and then for the owner.</param>
/// <param name="AlreadyThere">Training photos that existed for these panel photos before.</param>
/// <param name="Refused">Panel photos that could not be used.</param>
public sealed record TrainingWallPhotosResult(
    IReadOnlyList<Guid> Made, IReadOnlyList<Guid> AlreadyThere, IReadOnlyList<TrainingWallRefusal> Refused);
