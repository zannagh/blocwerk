// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>How a gym's map says how long ago a section was set.</summary>
internal static class GymMapWords
{
    /// <summary>The days since a set, none without a date; a date still to come counts as today.</summary>
    public static int? Days(DateOnly? set, DateOnly today) => set is { } day ? Math.Max(0, today.DayNumber - day.DayNumber) : null;

    /// <summary>The colour a section gets: "fresh" for a week, "month" for four, "older" after that, "none" without a date.</summary>
    public static string Age(int? days) => days switch { null => "none", <= 7 => "fresh", <= 28 => "month", _ => "older" };

    /// <summary>On a card: "Set 2 days ago".</summary>
    public static string SetAgo(int days) => days switch { 0 => "Set today", 1 => "Set yesterday", _ => $"Set {Ago(days)} ago" };

    /// <summary>A section's boulders and the latest set, as its card and the sheet's head say it; filtered, "2 of 9 boulders".</summary>
    public static string Meta(GymSectionCard card, DateOnly today, (int Matching, int Of)? filtered = null)
    {
        var count = filtered is { Of: > 0 } f ? $"{f.Matching} of {SectionPage.Count(f.Of)}" : SectionPage.Count(card.Boulders);
        return Days(card.LastSet, today) is { } days ? $"{count} · {SetAgo(days)}" : count;
    }

    /// <summary>What may stand under a section's name on the map, the longest first.</summary>
    public static string[][] Lines(GymSectionCard card, DateOnly today)
    {
        if (card.Boulders == 0)
        {
            return [["No boulders yet"]];
        }

        var count = SectionPage.Count(card.Boulders);
        string[][] shorter = [[count], [$"{card.Boulders}"]];
        return Days(card.LastSet, today) is { } days ? [[count, days == 0 ? "set today" : $"{Ago(days)} old"], .. shorter] : shorter;
    }

    /// <summary>What stands on a section greyed on a past day's map: set after that day, or nothing there then.</summary>
    public static string[][] Greyed(string why) =>
        why.StartsWith("Set ", StringComparison.Ordinal) ? [["Set after", "your day"], ["Set later"]] : [["Nothing", "that day"], ["None"]];

    private static string Ago(int days)
    {
        var (number, unit) = days switch
        {
            < 14 => (days, "day"),
            < 60 => ((int)Math.Round(days / 7.0, MidpointRounding.AwayFromZero), "week"),
            _ => ((int)Math.Round(days / 30.0, MidpointRounding.AwayFromZero), "month"),
        };
        return number == 1 ? $"1 {unit}" : $"{number} {unit}s";
    }
}
