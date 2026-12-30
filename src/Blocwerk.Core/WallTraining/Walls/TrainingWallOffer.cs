// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Walls;

/// <summary>What the owner can make training photos from now.</summary>
/// <param name="Generation">The wall's version the offer is about; handed back with the tap.</param>
/// <param name="Panels">The wall's panel photos, top to bottom, then left to right.</param>
public sealed record TrainingWallOffer(int Generation, IReadOnlyList<TrainingWallPanel> Panels);
