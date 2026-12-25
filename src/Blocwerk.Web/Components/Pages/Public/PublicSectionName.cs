// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms.Map;

namespace Blocwerk.Web.Components.Pages.Public;

/// <summary>A section's name inside its shape, on one line or two, when it roughly fits.</summary>
internal sealed record PublicSectionName(IReadOnlyList<string> Lines, double X, double Y)
{
    // A character is about this wide, in font sizes; there is no canvas here to measure with.
    private const double CharWidth = 0.6;

    /// <summary>Null when neither one line nor two lie inside the shape.</summary>
    public static PublicSectionName? Fit(string name, IReadOnlyList<GymMapPoint> shape, double size)
    {
        var x = (shape.Min(p => p.X) + shape.Max(p => p.X)) / 2;
        var y = (shape.Min(p => p.Y) + shape.Max(p => p.Y)) / 2;
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var half = (words.Length + 1) / 2;
        IReadOnlyList<string>[] tries = words.Length > 1
            ? [[name], [string.Join(' ', words[..half]), string.Join(' ', words[half..])]]
            : [[name]];
        var lines = tries.FirstOrDefault(t => Inside(shape, x, y, t.Max(l => l.Length) * size * CharWidth / 2, t.Count * size * 0.6));
        return lines is null ? null : new PublicSectionName(lines, x, y);
    }

    private static bool Inside(IReadOnlyList<GymMapPoint> shape, double x, double y, double wide, double high) =>
        GymMapShape.Contains(shape, x - wide, y - high) && GymMapShape.Contains(shape, x + wide, y - high)
        && GymMapShape.Contains(shape, x - wide, y + high) && GymMapShape.Contains(shape, x + wide, y + high);
}
