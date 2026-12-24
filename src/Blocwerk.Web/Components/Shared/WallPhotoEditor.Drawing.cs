// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Holds;

namespace Blocwerk.Web.Components.Shared;

/// <summary>Numbers and colours for the drawing on the photo.</summary>
public partial class WallPhotoEditor
{
    private static double RadDeg(double r) => r * 180.0 / Math.PI;
    private static string F2(double v) => v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

    private static string F(double v) => v.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
    private static string Pts(IEnumerable<(double X, double Y)> pts) =>
        string.Join(" ", pts.Select(p => $"{F(p.X * 100)},{F(p.Y * 100)}"));

    private static string GetCssColor(string? c) => HoldPalette.Hex(c);

    // A hold with no colour is drawn neutral, not in the palette's loud fallback pink (which also read as a pink hold):
    // its HoldMissingMark says what is missing.
    private static string GetHoldFillColor(Hold h, bool sel) =>
        sel ? "rgba(255,255,255,0.4)" : HoldCompleteness.MissingColor(h) ? "rgba(255,255,255,0.1)" : HoldPalette.Fill(h.Color);

    private static string GetHoldStrokeColor(Hold h) =>
        HoldCompleteness.MissingColor(h) ? "rgba(255,255,255,0.75)" : HoldPalette.Hex(h.Color);
}
