// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Map;

/// <summary>A wall drawn on a floor.</summary>
public sealed record GymMapLine(Guid Id, IReadOnlyList<GymMapPoint> Points);
