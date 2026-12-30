// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What the app's reads answer about a gym's boulders, one of which is <paramref name="Id"/>.</summary>
internal sealed record LevelReads(Guid Id, JsonElement List, JsonElement Page, JsonElement Similar, JsonElement Map, JsonElement Day)
{
    /// <summary>The boulder's level in the list, its page, the similar ones, the map and the day.</summary>
    public List<JsonElement> Rows() =>
    [
        Of(List.GetProperty("boulders")),
        Page.GetProperty("level"),
        Of(Similar),
        Of(Map.GetProperty("boulders")),
        Of(Day.GetProperty("sections").EnumerateArray().SelectMany(s => s.GetProperty("boulders").EnumerateArray())),
    ];

    private JsonElement Of(JsonElement boulders) => Of(boulders.EnumerateArray());

    private JsonElement Of(IEnumerable<JsonElement> boulders) =>
        boulders.Single(b => b.GetProperty("id").GetGuid() == Id).GetProperty("level");
}
