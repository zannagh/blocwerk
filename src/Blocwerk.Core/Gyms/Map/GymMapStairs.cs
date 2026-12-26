// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Map;

/// <summary>
/// Stairs on a floor. <see cref="X"/> and <see cref="Y"/> are the middle, <see cref="Turn"/> is in degrees clockwise.
/// </summary>
public sealed record GymMapStairs(Guid Id, double X, double Y, double Width, double Height, double Turn);
