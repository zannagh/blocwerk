// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Entities;

/// <summary>A painted surface of a grip.</summary>
/// <param name="X">Its centre across, in the shape's coordinates.</param>
/// <param name="Y">Its centre up.</param>
/// <param name="Z">Its centre out of the wall.</param>
/// <param name="PaintSha">SHA-256 of its paint (<see cref="HoldGripPaint"/>), lower-case hex.</param>
public sealed record GripSurface(double X, double Y, double Z, string PaintSha);
