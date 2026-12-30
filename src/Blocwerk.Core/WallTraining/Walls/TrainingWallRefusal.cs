// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Walls;

/// <summary>A panel photo no training photo could be made from, and why, for the owner.</summary>
public sealed record TrainingWallRefusal(Guid PanelId, string Message);
