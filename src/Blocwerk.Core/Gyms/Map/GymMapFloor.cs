// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Core.Gyms.Map;

/// <summary>One floor of a gym's map, measured in its own units from 0 to <see cref="Width"/> and <see cref="Height"/>.</summary>
public sealed record GymMapFloor(
    Guid Id,
    string Name,
    double Width,
    double Height,
    IReadOnlyList<GymMapPoint>? Outline,
    IReadOnlyList<GymMapLine> Walls,
    IReadOnlyList<GymMapSection> Sections,
    IReadOnlyList<GymMapLabel> Labels,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<GymMapArea>? Climbing = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<GymMapArea>? Mats = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<GymMapStairs>? Stairs = null);
