// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Walls;

/// <summary>One live panel photo; <paramref name="PhotoRevision"/> tells a photo that was cropped or removed since.</summary>
public sealed record TrainingWallPanelNow(Guid Id, int Col, int Row, int PhotoRevision);
