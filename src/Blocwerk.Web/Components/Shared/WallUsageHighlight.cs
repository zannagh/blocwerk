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

    /// <summary>The steps, the fewest boulders first; also the wall page's colour on each hold.</summary>
    public static IReadOnlyList<WallUsageStep> Steps { get; } =
    [
        new("u0", 0, "Never", "never used", "No boulder uses it", new("#ffffff", [2, 3], string.Empty)),
        new("u1", 1, "1", "used by 1 boulder", "Used by 1 boulder", Painted("#8f7bea")),
        new("u2", 2, "2–3", "used by 2 or 3 boulders", Boulders, Painted("#d95fb0")),
        new("u4", 4, "4–5", "used by 4 or 5 boulders", Boulders, Painted("#ff8a5c")),
        new("u6", 6, "6+", "used by 6 or more boulders", Boulders, Painted("#ffe680")),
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

    private static WallHighlightLook Painted(string color) => new(color, [], string.Empty) { Painted = true };

    private static WallHighlightChip Chip(WallUsageStep step, IReadOnlyList<(Guid Id, int Count)> holds)
    {
        var never = step.From == 0;
        return new WallHighlightChip(step.Key, step.Name, step.Word, step.Says, step.Look, [.. holds.Select(h => h.Id)])
        {
            StartsOff = never,
            Numbers = never ? null : [.. holds.Select(h => h.Count)],
        };
    }
}
