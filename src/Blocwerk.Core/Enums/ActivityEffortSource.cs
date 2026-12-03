// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>Where an activity's effort rating came from.</summary>
public enum ActivityEffortSource
{
    /// <summary>The climber chose it in Blocwerk.</summary>
    User = 0,

    /// <summary>The climber's rating of the matching workout in Apple Health.</summary>
    Health = 1,
}
