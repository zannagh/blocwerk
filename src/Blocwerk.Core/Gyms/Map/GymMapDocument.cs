// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Core.Gyms.Map;

/// <summary>A gym's one map: its floors, and in a draft the sections publishing removes (null when none).</summary>
public sealed record GymMapDocument(
    IReadOnlyList<GymMapFloor> Floors,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<GymMapRemoval>? Removed = null);
