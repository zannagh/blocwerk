// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Directions;

/// <summary>What a hold itself stores that decides its directions, so a reader that projects needs no whole hold.</summary>
public sealed record StoredDirections(
    double? PullDx,
    double? PullDy,
    double? SqueezeDx,
    double? SqueezeDy,
    double? TurnDeg = null,
    Guid? TurnFrameId = null,
    bool UseWallArrow = false,
    HoldForHand ForHand = HoldForHand.NotSaid,
    double Radius = 0)
{
    /// <summary>The stored values of <paramref name="hold"/>.</summary>
    public static StoredDirections Of(Hold hold) => new(
        hold.PullDx, hold.PullDy, hold.SqueezeDx, hold.SqueezeDy, hold.TurnDeg, hold.TurnFrameId, hold.UseWallArrow,
        hold.ForHand, hold.Radius);
}
