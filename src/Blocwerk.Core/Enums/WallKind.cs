// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>What a <see cref="Entities.Wall"/> row stands for. Stored as its number; append only.</summary>
public enum WallKind
{
    /// <summary>A wall of its own: a home wall or a gym's spray wall.</summary>
    Board = 0,

    /// <summary>
    /// A section of a gym, which carries the gym's boulders. It is no wall to anybody: no member, no link, no device, in
    /// no list of walls. Only <see cref="Access.GymClimberAccess"/> opens one, for one context at a time.
    /// </summary>
    Section = 1,
}
