// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Capture.Scan.Processing;

namespace Blocwerk.Web.Components.Shared.ModelCheck;

/// <summary>
/// The front view of a proposed 3D model as a drawing: its surfaces in mm from the drawing's top left corner, and where in
/// it, in percent, the names and numbers stand.
/// </summary>
public sealed class ModelCheckView
{
    private readonly double left;
    private readonly double top;

    /// <summary>Initializes a new instance of the <see cref="ModelCheckView"/> class around every surface of <paramref name="proposal"/>, the unsure ones too.</summary>
    /// <param name="proposal">The model.</param>
    public ModelCheckView(ScanModelProposal proposal)
        : this(proposal.Facets.Concat(proposal.Unsure))
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ModelCheckView"/> class around <paramref name="facets"/>.</summary>
    /// <param name="facets">Every surface and piece drawn.</param>
    public ModelCheckView(IEnumerable<ScanProposalFacet> facets)
    {
        var points = facets.SelectMany(f => f.FrontMm).ToList();
        if (points.Count == 0)
        {
            (Width, Height) = (1, 1);
            return;
        }

        (left, top) = (points.Min(p => p[0]), points.Max(p => p[1]));
        Width = Math.Max(1, points.Max(p => p[0]) - left);
        Height = Math.Max(1, top - points.Min(p => p[1]));
    }

    /// <summary>Width in mm.</summary>
    public double Width { get; }

    /// <summary>Height in mm.</summary>
    public double Height { get; }

    /// <summary>A number for markup, whatever the reader's language.</summary>
    /// <param name="value">The number.</param>
    /// <returns>At most two decimals, with a point.</returns>
    public static string N(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>A point of the front view in the drawing, whose y goes down.</summary>
    /// <param name="point">[x, z] in mm.</param>
    /// <returns>x and y in mm.</returns>
    public (double X, double Y) At(double[] point) => (point[0] - left, top - point[1]);

    /// <summary>The corners of <paramref name="facet"/> for an SVG polygon; empty when it has no outline.</summary>
    /// <param name="facet">The surface.</param>
    /// <returns>"x,y x,y …".</returns>
    public string Corners(ScanProposalFacet facet) =>
        string.Join(' ', facet.FrontMm.Select(At).Select(p => $"{N(p.X)},{N(p.Y)}"));

    /// <summary>Where the middle of <paramref name="facet"/> is, and how wide it is; null when it has no outline.</summary>
    /// <param name="facet">The surface.</param>
    /// <returns>Percent of the drawing.</returns>
    public (double X, double Y, double Width)? Middle(ScanProposalFacet facet)
    {
        if (facet.FrontMm.Count == 0)
        {
            return null;
        }

        var points = facet.FrontMm.Select(At).ToList();
        var (x, y) = Centroid(points);
        return (100 * x / Width, 100 * y / Height, 100 * (points.Max(p => p.X) - points.Min(p => p.X)) / Width);
    }

    /// <summary>The centre of area; the middle of the box around them when they enclose none (a surface seen from its edge).</summary>
    private static (double X, double Y) Centroid(List<(double X, double Y)> points)
    {
        double area = 0;
        double x = 0;
        double y = 0;
        for (var i = 0; i < points.Count; i++)
        {
            var (a, b) = (points[i], points[(i + 1) % points.Count]);
            var cross = (a.X * b.Y) - (b.X * a.Y);
            area += cross;
            x += (a.X + b.X) * cross;
            y += (a.Y + b.Y) * cross;
        }

        return Math.Abs(area) < 1
            ? ((points.Min(p => p.X) + points.Max(p => p.X)) / 2, (points.Min(p => p.Y) + points.Max(p => p.Y)) / 2)
            : (x / (3 * area), y / (3 * area));
    }
}
