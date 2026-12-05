// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>Why an area is left out of training.</summary>
public enum TrainingIgnoreReason
{
    Other = 0,
    Person = 1,
    Mat = 2,
    FarWall = 3,
    Blurred = 4,
}
