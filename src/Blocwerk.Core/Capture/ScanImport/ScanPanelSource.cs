// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.ScanImport;

/// <summary>
/// EXPERIMENTAL. One panel photo of an imported wall: an orthophoto of a facet or a perspective render, and how a point
/// of it (fractions of width and height) maps onto the wall model.
/// </summary>
/// <param name="Col">Panel column.</param>
/// <param name="Row">Panel row.</param>
/// <param name="Jpeg">The photo.</param>
/// <param name="Locate">Image fractions → facet point, or null where the photo shows no facet.</param>
public sealed record ScanPanelSource(int Col, int Row, byte[] Jpeg, Func<double, double, ScanPlanePoint?> Locate)
{
    /// <summary>A facet orthophoto as a panel: the plane point comes straight from its grid.</summary>
    public static ScanPanelSource Of(ScanOrthoImage image, int col) =>
        new(col, 0, image.Jpeg, (x, y) =>
        {
            var (a, b) = image.PlaneMm(x, y);
            return new ScanPlanePoint(image.FacetId, a, b);
        });
}
