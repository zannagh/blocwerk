// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Blocwerk.Core.Gyms.Map;

/// <summary>How a map is written and read.</summary>
internal static class GymMapJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static GymMapDocument Read(string json) => JsonSerializer.Deserialize<GymMapDocument>(json, Options)!;

    public static bool Same<T>(T first, T second) => Write(first) == Write(second);
}
