// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms.Map;

namespace Blocwerk.Web.Components.Pages.Public;

/// <summary>A section's name inside its shape, on one line or two, when it roughly fits.</summary>
internal sealed record PublicSectionName(IReadOnlyList<string> Lines, double X, double Y)
{
    // A character is about this wide, in font sizes; there is no canvas here to measure with.
    private const double CharWidth = 0.6;

    // Where in the shape's box a name is tried: its middle first, then around it, for a shape with a corner cut out.
    private static readonly double[] Tried = [0.5, 0.35, 0.65, 0.2, 0.8];

    /// <summary>Null when neither one line nor two lie inside the shape, or nothing of it is left.</summary>
    public static PublicSectionName? Fit(string name, IReadOnlyList<GymMapPoint> shape, double size, bool oneLine = false)
    {
        if (shape.Count == 0)
        {
            return null;
        }

        var (left, top) = (shape.Min(p => p.X), shape.Min(p => p.Y));
        var (wide, high) = (shape.Max(p => p.X) - left, shape.Max(p => p.Y) - top);
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var half = (words.Length + 1) / 2;
        IReadOnlyList<string>[] tries = words.Length > 1 && !oneLine
            ? [[name], [string.Join(' ', words[..half]), string.Join(' ', words[half..])]]
            : [[name]];
        var fitting =
            from down in Tried
            from along in Tried
            from lines in tries
            let spot = new PublicSectionName(lines, left + (wide * along), top + (high * down))
            where Inside(shape, spot.X, spot.Y, HalfWidth(lines, size), lines.Count * size * 0.6)
            select spot;
        return fitting.FirstOrDefault();
    }

    /// <summary>The name in the middle of the shape's box, for a section too narrow for <see cref="Fit"/>: its pill sticks out over the edge.</summary>
    public static PublicSectionName Loose(string name, IReadOnlyList<GymMapPoint> shape) =>
        new([name], (shape.Min(p => p.X) + shape.Max(p => p.X)) / 2, (shape.Min(p => p.Y) + shape.Max(p => p.Y)) / 2);

    /// <summary>Half of what the longest line takes, roughly.</summary>
    public static double HalfWidth(IReadOnlyList<string> lines, double size) => lines.Max(l => l.Length) * size * CharWidth / 2;

    private static bool Inside(IReadOnlyList<GymMapPoint> shape, double x, double y, double wide, double high) =>
        GymMapShape.Contains(shape, x - wide, y - high) && GymMapShape.Contains(shape, x + wide, y - high)
        && GymMapShape.Contains(shape, x - wide, y + high) && GymMapShape.Contains(shape, x + wide, y + high);
}
