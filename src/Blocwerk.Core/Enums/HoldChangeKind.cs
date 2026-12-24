// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>What the last wall update did to a hold, as the wall editor highlights it. A hold is of one kind at most.</summary>
public enum HoldChangeKind
{
    /// <summary>It was not on the wall before.</summary>
    New,

    /// <summary>It moved or turned, or possibly did (<see cref="HoldMoveOutcome.Possible"/>): measured, and marked for a person to check.</summary>
    Moved,

    /// <summary>Marked as changed, without a measured move.</summary>
    Changed,

    /// <summary>The update did not find it again, and nobody has said that it is still there.</summary>
    NotFound,
}
