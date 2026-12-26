// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Core.Gyms.Map;

/// <summary>How thick a wall line is drawn.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<GymMapThickness>))]
public enum GymMapThickness
{
    [JsonStringEnumMemberName("thin")]
    Thin,

    [JsonStringEnumMemberName("thick")]
    Thick,

    /// <summary>Taken as it comes in and never stored: a line without a thickness is a normal one.</summary>
    [JsonStringEnumMemberName("normal")]
    Normal,
}
