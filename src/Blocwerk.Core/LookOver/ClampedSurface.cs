// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.LookOver;

/// <summary>A surface of a scan's model whose measured angle a wall cannot have.</summary>
/// <param name="Name">The surface.</param>
/// <param name="MeasuredDeg">What the scan measured; negative leans back.</param>
/// <param name="SetDeg">What the wall has instead.</param>
public sealed record ClampedSurface(string Name, int MeasuredDeg, int SetDeg);
