// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Walls;

/// <summary>One panel photo of the offer.</summary>
/// <param name="PanelId">The panel.</param>
/// <param name="Col">Its place on the wall, as on <see cref="Entities.WallPanel"/>.</param>
/// <param name="Row">Its place on the wall.</param>
/// <param name="Holds">The holds that go in: the live ones, without virtual holds.</param>
/// <param name="ToCheck">Those of them nobody vouched for on this photo.</param>
/// <param name="ProjectId">The training photo already made from it, or null.</param>
public sealed record TrainingWallPanel(Guid PanelId, int Col, int Row, int Holds, int ToCheck, Guid? ProjectId);
