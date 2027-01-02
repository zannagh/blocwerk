// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Numerics;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Directions;

/// <summary>
/// What a 3D shape says about its first grip, in the shape's frame: x to the right, y up, z out of the wall.
/// </summary>
/// <param name="FrameId">The shape's frame.</param>
/// <param name="Pull">The way a climber pulls.</param>
/// <param name="Pinch">The two surface centres of a pinch, or null.</param>
/// <param name="Hand">The hand the grip is for.</param>
public sealed record ShapeDirection(Guid FrameId, Vector3 Pull, (Vector3 First, Vector3 Second)? Pinch, HoldForHand Hand);
