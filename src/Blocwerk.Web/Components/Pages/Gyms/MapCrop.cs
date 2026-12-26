// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms.Map;
using Blocwerk.Web.Components.Pages.Public;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>The piece of a floor that shows a section with a little of what is around it, in floor units.</summary>
/// <param name="X">From the left.</param>
/// <param name="Y">From the top.</param>
/// <param name="Width">How wide.</param>
/// <param name="Height">How high.</param>
public sealed record MapCrop(double X, double Y, double Width, double Height)
{
    // As gym-map-spot.js has it.
    private const double Margin = 1.6;

    internal string Ratio => $"{SvgWords.Number(Width)} / {SvgWords.Number(Height)}";

    internal string ViewBox => $"{SvgWords.Number(X)} {SvgWords.Number(Y)} {SvgWords.Number(Width)} {SvgWords.Number(Height)}";

    // Floor units of one pixel where the drawing is 358 wide and 220 high at most, as on a phone.
    internal double Pixel => Math.Max(Width / 358, Height / 220);

    internal static MapCrop Around(IReadOnlyList<GymMapPoint> shape)
    {
        var (left, top) = (shape.Min(p => p.X) - Margin, shape.Min(p => p.Y) - Margin);
        return new MapCrop(left, top, shape.Max(p => p.X) + Margin - left, shape.Max(p => p.Y) + Margin - top);
    }

    /// <summary>The part of a shape that shows, so that a name is written inside it: cut of gym-map-spot.js.</summary>
    internal IReadOnlyList<GymMapPoint> Cut(IReadOnlyList<GymMapPoint> shape)
    {
        var left = Side(shape, p => p.X - X);
        var right = Side(left, p => X + Width - p.X);
        var top = Side(right, p => p.Y - Y);
        return Side(top, p => Y + Height - p.Y);
    }

    /// <summary>Whether a label's words lie inside, roughly.</summary>
    internal bool Holds(GymMapLabel label, double size)
    {
        var half = PublicSectionName.HalfWidth([label.Text], size);
        return label.X - half >= X && label.X + half <= X + Width && label.Y - (size / 2) >= Y && label.Y + (size / 2) <= Y + Height;
    }

    // What lies on the side of a line where `depth` is not negative.
    private static List<GymMapPoint> Side(IReadOnlyList<GymMapPoint> shape, Func<GymMapPoint, double> depth)
    {
        var kept = new List<GymMapPoint>();
        for (var i = 0; i < shape.Count; i++)
        {
            var (from, to) = (shape[i], shape[(i + 1) % shape.Count]);
            var (a, b) = (depth(from), depth(to));
            if (a >= 0)
            {
                kept.Add(from);
            }

            if ((a >= 0) != (b >= 0))
            {
                var k = a / (a - b);
                kept.Add(new GymMapPoint(from.X + ((to.X - from.X) * k), from.Y + ((to.Y - from.Y) * k)));
            }
        }

        return kept;
    }
}
