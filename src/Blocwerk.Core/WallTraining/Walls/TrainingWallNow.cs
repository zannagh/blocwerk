// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Walls;

/// <summary>A wall as it was read for making training photos: its version and its live panel photos.</summary>
public sealed record TrainingWallNow(Guid WallId, string Name, int Generation, List<TrainingWallPanelNow> Panels);
