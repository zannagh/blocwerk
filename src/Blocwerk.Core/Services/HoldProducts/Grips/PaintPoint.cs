// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Numerics;

namespace Blocwerk.Core.Services.HoldProducts.Grips;

/// <summary>A painted point: where it is on the shape, in metres, and which way the surface faced there.</summary>
internal readonly record struct PaintPoint(Vector3 Place, Vector3 Normal);
