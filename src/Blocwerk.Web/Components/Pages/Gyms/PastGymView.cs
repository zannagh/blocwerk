// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// A gym as it was on the day of the past session open for logging: its sections with what hung then (archived since or
/// not), the dots of those boulders, and for a section where nothing hung that day, why it is greyed.
/// </summary>
/// <param name="Day">The session's day.</param>
/// <param name="Sections">The open sections with that day's boulders, colours and latest set.</param>
/// <param name="OnMap">The boulders that hung that day, as the map draws them.</param>
/// <param name="Hung">The ids of those boulders.</param>
/// <param name="Why">For each section without a boulder that day: why it is greyed.</param>
public sealed record PastGymView(
    DateOnly Day,
    IReadOnlyList<GymSectionCard> Sections,
    IReadOnlyList<GymMapBoulder> OnMap,
    IReadOnlySet<Guid> Hung,
    IReadOnlyDictionary<Guid, string> Why)
{
    /// <summary>The gym on <paramref name="day"/>, from what stands now and what hung then.</summary>
    /// <param name="day">What hung that day.</param>
    /// <param name="now">The open sections as they are now.</param>
    /// <param name="onMapNow">The boulders on the map now, for the styles of those still there; null when not read.</param>
    /// <returns>The view of that day.</returns>
    public static PastGymView Of(GymDay day, IReadOnlyList<GymSectionCard> now, IReadOnlyList<GymMapBoulder>? onMapNow)
    {
        var then = day.Sections.ToDictionary(s => s.Id);
        var tags = (onMapNow ?? []).ToDictionary(b => b.Id, b => b.Tags);
        var why = new Dictionary<Guid, string>();
        var cards = new List<GymSectionCard>();
        foreach (var card in now)
        {
            if (then.TryGetValue(card.Id, out var section))
            {
                cards.Add(new GymSectionCard(card.Id, card.Name, section.Boulders.Count, section.Boulders.Max(b => b.SetOn), Colors(section)));
            }
            else
            {
                why[card.Id] = card.LastSet is { } set && set > day.Day
                    ? $"Set {SectionPage.Day(set)}, after your day: not shown"
                    : "Nothing hung here that day";
                cards.Add(card with { Boulders = 0, LastSet = null, Colors = [] });
            }
        }

        var onMap = day.Sections
            .SelectMany(s => s.Boulders.Select(b => new GymMapBoulder(
                b.Id, s.Id, b.Name, b.Grade, b.HoldColor, b.SetOn, b.Place, b.Logged, tags.GetValueOrDefault(b.Id), b.Level)))
            .ToList();
        return new PastGymView(day.Day, cards, onMap, onMap.Select(b => b.Id).ToHashSet(), why);
    }

    private static List<string> Colors(GymDaySection section) =>
        [.. SectionColors.Keys.Where(key => section.Boulders.Any(b => b.HoldColor == key))];
}
