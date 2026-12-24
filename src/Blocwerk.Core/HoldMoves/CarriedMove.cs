// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.HoldMoves;

/// <summary>What was measured when a hold was carried into the current generation (<see cref="Entities.HoldGenerationLink"/>).</summary>
/// <param name="DistanceMm">How far it moved, mm.</param>
/// <param name="RotationDeg">How far it turned, degrees, when that could be told.</param>
/// <param name="Outcome">The verdict on the move.</param>
public sealed record CarriedMove(double DistanceMm, double? RotationDeg, HoldMoveOutcome Outcome)
{
    /// <summary>Gets a value indicating whether the hold counts as moved: a possible move does, one that is only suspected does not.</summary>
    public bool IsMove => Outcome is HoldMoveOutcome.Kept or HoldMoveOutcome.Removed or HoldMoveOutcome.Possible;
}
