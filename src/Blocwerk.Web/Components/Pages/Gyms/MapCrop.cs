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
}
