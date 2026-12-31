// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Entities;

/// <summary>The ways a hold product can be mounted, or a hold is. <see cref="None"/>: nobody said.</summary>
[Flags]
public enum HoldMounts
{
    None = 0,

    /// <summary>Wood screws (Spax).</summary>
    Screw = 1,

    /// <summary>A bolt into a T-nut.</summary>
    Bolt = 2,
}
