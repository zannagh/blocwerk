// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining.Walls;

namespace Blocwerk.Web.Controllers.WallTraining;

/// <summary>One panel photo of the offer.</summary>
/// <param name="PanelId">The panel.</param>
/// <param name="Col">Its column on the wall.</param>
/// <param name="Row">Its row on the wall.</param>
/// <param name="Holds">The holds that go in.</param>
/// <param name="ToCheck">Those of them nobody vouched for on this photo.</param>
/// <param name="ProjectId">The training photo already made from it, or null.</param>
public sealed record DeviceTrainingWallPanel(Guid PanelId, int Col, int Row, int Holds, int ToCheck, Guid? ProjectId)
{
    internal static DeviceTrainingWallPanel From(TrainingWallPanel panel) =>
        new(panel.PanelId, panel.Col, panel.Row, panel.Holds, panel.ToCheck, panel.ProjectId);
}
