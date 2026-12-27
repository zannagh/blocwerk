// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Public;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Public;

/// <summary>One dot of <see cref="PublicGymMap"/>.</summary>
public partial class PublicGymDot
{
    [Parameter]
    [EditorRequired]
    public PublicSectionBoulder Boulder { get; set; } = null!;

    /// <summary>Gets or sets the radius in floor units.</summary>
    [Parameter]
    [EditorRequired]
    public double Radius { get; set; }

    /// <summary>Gets or sets a value indicating whether a script sizes the dot by the zoom, as the signed-in map does, and shows the grade from far in.</summary>
    [Parameter]
    public bool Fluid { get; set; }

    /// <summary>Gets or sets the grade written in the dot, or null.</summary>
    [Parameter]
    public string? Grade { get; set; }

    // White or dark, whichever stands out more from a #rrggbb: textOn of gym-map-dots.js.
    private static string TextClass(string fill)
    {
        var light = (0.2126 * Channel(fill, 1)) + (0.7152 * Channel(fill, 3)) + (0.0722 * Channel(fill, 5));
        return 1.05 / (light + 0.05) >= (light + 0.05) / 0.057 ? "light" : "dark";
    }

    private static double Channel(string fill, int at)
    {
        var c = int.Parse(fill.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    // A quarter of a dot, clockwise from the top.
    private static string Quarter(double x, double y, double r, int index)
    {
        (double X, double Y)[] rim = [(x, y - r), (x + r, y), (x, y + r), (x - r, y)];
        var (from, to) = (rim[index], rim[(index + 1) % rim.Length]);
        return $"M{SvgWords.Number(x)} {SvgWords.Number(y)}L{SvgWords.Number(from.X)} {SvgWords.Number(from.Y)}A{SvgWords.Number(r)} {SvgWords.Number(r)} 0 0 1 {SvgWords.Number(to.X)} {SvgWords.Number(to.Y)}Z";
    }
}
