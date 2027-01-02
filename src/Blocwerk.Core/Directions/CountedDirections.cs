// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Directions;

/// <summary>The directions that count for a hold, in photo fractions like the stored ones, and the hand to show.</summary>
public sealed record CountedDirections(
    ShapePoint? Pull, DirectionSource From, ShapePoint? Squeeze, DirectionSource SqueezeFrom, HoldForHand Hand)
{
    /// <summary>True when something comes from the 3D shape, so the stored values are not the whole answer.</summary>
    public bool UsesShape => From == DirectionSource.Scan || SqueezeFrom == DirectionSource.Scan;
}
