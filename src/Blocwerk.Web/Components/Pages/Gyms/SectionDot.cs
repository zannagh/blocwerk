// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Holds;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>A boulder's dot as gym-map-spot.js draws it.</summary>
/// <param name="Id">The boulder.</param>
/// <param name="At">Its place on the floor.</param>
/// <param name="Fill">The colour of its holds, four of them for several.</param>
/// <param name="Grade">Its grade in the reader's scale, or null.</param>
/// <param name="Checks">What the reader did on it, as <see cref="ChecksOf"/> counts it.</param>
/// <param name="Pale">Whether the list is filtered to a style or hold type that only climbers named on it.</param>
public sealed record SectionDot(Guid Id, double[] At, string[] Fill, string? Grade, int Checks = 0, bool Pale = false)
{
    // Only those with a place inside the section as it is drawn now.
    internal static IReadOnlyList<SectionDot> Of(
        IEnumerable<SectionBoulderView> boulders, SectionSpot spot, bool preferFont, IReadOnlyDictionary<Guid, AttemptType>? mine = null, SectionTag? like = null) =>
    [
        .. boulders.Where(b => Inside(b, spot)).Select(b => new SectionDot(
            b.Id,
            [b.Place!.X, b.Place.Y],
            Fills(b.HoldColor),
            b.Grade is { } grade ? GradeScale.Display(grade, preferFont) : null,
            ChecksOf(mine is not null && mine.TryGetValue(b.Id, out var best) ? best : null),
            like is not null && !like.NamedByGym(b.Tags))),
    ];

    /// <summary>The check marks of the reader's best result: one for a send, two for a flash, none for a try or nothing.</summary>
    internal static int ChecksOf(AttemptType? best) => best switch { AttemptType.Flash => 2, AttemptType.Send => 1, _ => 0 };

    internal static bool Inside(SectionBoulderView boulder, SectionSpot spot) =>
        boulder.Place is { } at && GymMapShape.Contains(spot.Shape, at.X, at.Y);

    internal static string[] Fills(string? color) =>
        color == SectionColors.Several ? GymMapPart.SeveralFill : [HoldPalette.Hex(color)];
}
