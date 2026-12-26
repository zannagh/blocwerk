// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Map;

/// <summary>A closed shape on a floor, a climbing wall or a mat. It is tied to no section.</summary>
public sealed record GymMapArea(Guid Id, IReadOnlyList<GymMapPoint> Points);
