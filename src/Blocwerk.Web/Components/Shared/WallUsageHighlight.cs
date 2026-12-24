// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// The highlight "Usage": how many boulders use a hold, as a colour on the hold that gets lighter with use, so it also reads
/// without colour vision. The steps are the same on every wall.
/// </summary>
public static class WallUsageHighlight
{
    /// <summary>What the scripts call it.</summary>
    public const string Key = "usage";

    private const string Boulders = "Used by {0} boulders";

    private static readonly (string Key, int From, string Name, string Word, string Says, string Color)[] Steps =
    [
        ("u0", 0, "Never", "never used", "No boulder uses it", "#ffffff"),
        ("u1", 1, "1", "used by 1 boulder", "Used by 1 boulder", "#8f7bea"),
        ("u2", 2, "2–3", "used by 2 or 3 boulders", Boulders, "#d95fb0"),
        ("u4", 4, "4–5", "used by 4 or 5 boulders", Boulders, "#ff8a5c"),
        ("u6", 6, "6+", "used by 6 or more boulders", Boulders, "#ffe680"),
    ];

    /// <summary>The highlight.</summary>
    /// <param name="holds">The holds on the photo.</param>
    /// <param name="usage">The boulders of each hold; null while they are not known.</param>
    /// <param name="failed">They could not be read.</param>
    /// <returns>The highlight; without the usage its chips have no holds yet.</returns>
    public static WallHighlight Of(IEnumerable<Hold> holds, IReadOnlyDictionary<Guid, List<HoldUsageRef>>? usage, bool failed)
    {
        var counted = (usage is null ? [] : holds)
            .Select(h => (h.Id, Count: usage!.TryGetValue(h.Id, out var refs) ? refs.Count : 0))
            .ToLookup(h => Steps.Last(s => s.From <= h.Count).Key);
        return new WallHighlight(
            Key,
            "Usage",
            "How many boulders use each hold",
            "There is no hold on this photo",
            "in use",
            [.. Steps.Select(s => Chip(s, [.. counted[s.Key]]))])
        {
            Legend = "Boulders per hold, and the number of holds",
            OnDemand = true,
            Pending = usage is not null ? null : failed ? "The boulders could not be read. Turn it off and on again." : "One moment",
        };
    }

    private static WallHighlightChip Chip(
        (string Key, int From, string Name, string Word, string Says, string Color) step,
        IReadOnlyList<(Guid Id, int Count)> holds)
    {
        var never = step.From == 0;
        var look = new WallHighlightLook(step.Color, never ? [2, 3] : [], string.Empty) { Painted = !never };
        return new WallHighlightChip(step.Key, step.Name, step.Word, step.Says, look, [.. holds.Select(h => h.Id)])
        {
            StartsOff = never,
            Numbers = never ? null : [.. holds.Select(h => h.Count)],
        };
    }
}
