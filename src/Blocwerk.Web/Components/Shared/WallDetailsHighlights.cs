// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// The highlights "Missing details" and "Suggested colours": what is left to say about the holds. Their counts are always
/// known; which holds they are is sent only while one of them is on.
/// </summary>
public static class WallDetailsHighlights
{
    /// <summary>What the scripts call the missing details.</summary>
    public const string MissingKey = "missing";

    /// <summary>What the scripts call the suggested colours.</summary>
    public const string SuggestedKey = "suggested";

    private const string Drop = "M12 3c4 5 6 8 6 11a6 6 0 0 1-12 0c0-3 2-6 6-11";
    private const string Fingers = "M7 20v-9M12 20V5M17 20v-9";
    private const string QuestionMark = "M8 9a4 4 0 1 1 5.5 3.7c-1 .4-1.5 1.1-1.5 2.3M12 19.5v.01";

    /// <summary>
    /// The holds without a colour, and those with one but without a grip type. The second chip starts off: on many walls
    /// nobody records the grip type, and it is true of every hand hold there.
    /// </summary>
    /// <param name="holds">The holds on the photo.</param>
    /// <param name="isOn">Whether it is on, and its holds are to be sent.</param>
    /// <returns>The highlight.</returns>
    public static WallHighlight Missing(IReadOnlyCollection<Hold> holds, bool isOn) => new(
        MissingKey,
        "Missing details",
        "Holds without a colour or a grip type",
        "Every hold has its colour and its grip type",
        "without a colour",
        [
            Chip("nc", "No colour", "without a colour", "It has no colour yet", new("#ffc94d", [], Drop), holds.Where(HoldCompleteness.MissingColor), isOn),
            Chip(
                "nt",
                "No grip type",
                "without a grip type",
                "It has no grip type yet",
                new("#7cbcff", [7, 3], Fingers),
                holds.Where(h => !HoldCompleteness.MissingColor(h) && HoldCompleteness.MissingHandType(h)),
                isOn) with { StartsOff = true },
        ])
    {
        OnDemand = true, Pending = isOn ? null : "One moment",
    };

    /// <summary>The holds whose colour the detection read from the photo and nobody has confirmed.</summary>
    /// <param name="holds">The holds on the photo.</param>
    /// <param name="isOn">Whether it is on, and its holds are to be sent.</param>
    /// <returns>The highlight.</returns>
    public static WallHighlight Suggested(IReadOnlyCollection<Hold> holds, bool isOn) => new(
        SuggestedKey,
        "Suggested colours",
        "Read from the photo, not confirmed yet",
        "None is waiting on this photo",
        "with a suggested colour",
        [Chip("sc", "Suggested", "with a suggested colour", "Its colour is only suggested", new("#5be0d8", [6, 3], QuestionMark), holds.Where(SuggestedColorBadge.Shows), isOn)])
    {
        OnDemand = true, Pending = isOn ? null : "One moment", Answered = "You can still change its colour",
    };

    private static WallHighlightChip Chip(string key, string name, string word, string says, WallHighlightLook look, IEnumerable<Hold> holds, bool isOn)
    {
        List<Guid> ids = [.. holds.Select(h => h.Id)];
        return new WallHighlightChip(key, name, word, says, look, isOn ? ids : []) { Total = ids.Count };
    }
}
