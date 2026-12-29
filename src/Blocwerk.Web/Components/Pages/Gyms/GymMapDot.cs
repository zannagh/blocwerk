// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>A boulder's dot as gym-map.js draws it.</summary>
/// <param name="Id">The boulder.</param>
/// <param name="Section">Its section.</param>
/// <param name="At">Its place on the floor.</param>
/// <param name="Fill">The colour of its holds, four of them for several.</param>
/// <param name="Grade">Its grade as <see cref="GradeReader"/> shows it, or null.</param>
/// <param name="Checks">What the reader did on it, as <see cref="SectionDot.ChecksOf"/> counts it.</param>
/// <param name="Pale">Whether the map is filtered to a style or hold type that only climbers named on it.</param>
public sealed record GymMapDot(Guid Id, Guid Section, double[] At, string[] Fill, string? Grade, int Checks = 0, bool Pale = false)
{
    /// <summary>A shown grade as a dot has room for it: "6A/" for "6A/6A+", the boulder's page says the whole.</summary>
    /// <param name="grade">The grade as shown, or null.</param>
    /// <returns>What the dot says.</returns>
    public static string? Short(string? grade) => grade?.IndexOf('/') is { } cut and > 0 ? grade[..(cut + 1)] : grade;
}
