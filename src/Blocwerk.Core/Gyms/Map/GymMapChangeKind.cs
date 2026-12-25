// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Core.Gyms.Map;

/// <summary>What happened to a thing on the map.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<GymMapChangeKind>))]
public enum GymMapChangeKind
{
    Added,
    Renamed,
    Moved,
    Removed,
}
