// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>What the page shows, for its parts and for the script that draws the floor.</summary>
public partial class GymMapPart
{
    private GymMapShown Shown => new()
    {
        GymId = GymId,
        Map = Plan,
        Floor = floor,
        Sections = Sections,
        Today = Today,
        Past = Past,
        Open = open,
        Tapped = tapped,
        Reads = Reads,
        Loggable = Loggable,
        Filter = filter,
        Filtering = filtering,
        Grades = grades,
        Colors = colors,
        Tags = tags,
        Standing = standing,
        Matching = matching,
    };

    // The floor as the script draws it: what is drawn, with the words that may stand on each section.
    private object Drawing() => new
    {
        floor.Id,
        floor.Width,
        floor.Height,
        Filtered = filter.IsSet,
        Filtering = filtering,
        Tapped = tapped?.Id,
        Dots = Dots(floor),
        Outline = GymMapDrawing.Points(floor.Outline),
        Walls = GymMapDrawing.Walls(floor),
        Mats = GymMapDrawing.Areas(floor.Mats),
        Climbing = GymMapDrawing.Areas(floor.Climbing),
        Stairs = GymMapDrawing.Stairs(floor),
        Labels = floor.Labels.Select(l => new { l.Text, At = new[] { l.X, l.Y } }),
        Sections = from section in floor.Sections
                   join card in Sections on section.Id equals card.Id
                   where section.Points is not null
                   select new
                   {
                       card.Id,
                       card.Name,
                       Points = GymMapDrawing.Points(section.Points),
                       Age = GymMapWords.Age(GymMapWords.Days(card.LastSet, Today)),
                       Pale = (filter.IsSet && !matching[card.Id].Any()) || Past?.Why.ContainsKey(card.Id) == true,
                       Count = Past?.Why.GetValueOrDefault(card.Id) is { } why ? GymMapWords.Greyed(why) : GymMapWords.Done(matching[card.Id].Select(b => SectionDot.ChecksOf(b.Best))),
                   },
    };
}
