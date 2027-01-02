// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>
/// One way to grip a shape: one surface, or two for a pinch, and the direction a climber pulls, in the shape's frame
/// (x to the right, y up, z out of the wall).
/// </summary>
/// <param name="X">The pull direction across, part of a unit vector.</param>
/// <param name="Y">The pull direction up.</param>
/// <param name="Z">The pull direction out of the wall.</param>
/// <param name="Hand">The hand the grip is for.</param>
/// <param name="Surfaces">One surface, or the two of a pinch.</param>
public sealed record ShapeGrip(double X, double Y, double Z, HoldForHand Hand, IReadOnlyList<GripSurface> Surfaces);
