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

    /// <summary>What stands under a section's name on the map: "11/21", the boulders the reader sent or flashed of those shown; null for none.</summary>
    public static string? Done(IEnumerable<int> checks)
    {
        var all = checks.ToList();
        return all.Count == 0 ? null : $"{all.Count(c => c > 0)}/{all.Count}";
    }

    /// <summary>What stands in a section's pill on a past day's map instead of its number: set after that day, or nothing there then.</summary>
    public static string Greyed(string why) => why.StartsWith("Set ", StringComparison.Ordinal) ? "Set later" : "None";

    /// <summary>
    /// What stands on each floor's button over the map: a short name ("Ground floor" is G, "Level 2" is L2), or the
    /// floors' numbers when the short names would clash or a name gives nothing to shorten.
    /// </summary>
    public static IReadOnlyList<string> FloorLabels(IReadOnlyList<string> names)
    {
        var shortened = names.Select(Abbreviate).ToList();
        var clash = shortened.Any(string.IsNullOrEmpty) || shortened.Distinct(StringComparer.OrdinalIgnoreCase).Count() != shortened.Count;
        return clash ? names.Select((_, i) => (i + 1).ToString()).ToList() : shortened;
    }

    private static string Abbreviate(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (words.Count > 1 && words[^1].Equals("floor", StringComparison.OrdinalIgnoreCase))
        {
            words.RemoveAt(words.Count - 1);
        }

        return string.Concat(words.Select(w => char.IsDigit(w[0]) ? w : char.ToUpperInvariant(w[0]).ToString()));
    }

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
