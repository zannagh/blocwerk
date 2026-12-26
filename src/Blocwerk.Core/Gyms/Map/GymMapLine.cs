// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Core.Gyms.Map;

/// <summary>A wall drawn on a floor. <see cref="Thickness"/> null: a normal one.</summary>
public sealed record GymMapLine(
    Guid Id,
    IReadOnlyList<GymMapPoint> Points,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GymMapThickness? Thickness = null);
