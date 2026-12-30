// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>Why an administrator does not use a version. Its owner reads it. Stored as a number: never renumber.</summary>
public enum TrainingRejectReason
{
    Blurred = 1,
    OutlinesDoNotFit = 2,
    PersonVisible = 3,
    RightsUnclear = 4,
    NoClimbingWall = 5,
}
