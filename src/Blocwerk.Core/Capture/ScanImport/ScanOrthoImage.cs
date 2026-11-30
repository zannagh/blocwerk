// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Geometry;
using SkiaSharp;

namespace Blocwerk.Core.Capture.ScanImport;

/// <summary>
/// EXPERIMENTAL. One facet orthophoto, scaled down to the app's photo sizes, with the plane rectangle it covers.
/// </summary>
/// <param name="FacetId">The facet.</param>
/// <param name="Jpeg">The scaled JPEG.</param>
/// <param name="WidthPx">Its width.</param>
/// <param name="HeightPx">Its height.</param>
/// <param name="Bounds">The plane rectangle (mm) the image covers, edge to edge.</param>
public sealed record ScanOrthoImage(string FacetId, byte[] Jpeg, int WidthPx, int HeightPx, PlaneRectMm Bounds)
{
    /// <summary>
    /// Reads <paramref name="path"/>, checks that its size fits <paramref name="facet"/>'s extent at
    /// <see cref="ScanPipelineFolder.MmPerPx"/> (so it was made from this wall model), and scales it to
    /// <paramref name="mmPerPx"/> (never up), at most <paramref name="maxSidePx"/> on its long side.
    /// </summary>
    public static ScanOrthoImage Load(string path, WallGeometryFacet facet, double mmPerPx, int maxSidePx)
    {
        using var source = SKBitmap.Decode(path) ?? throw new InvalidOperationException($"{path} is not an image.");
        var e = facet.ExtentMm ?? throw new InvalidOperationException($"Facet {facet.Id} has no extent.");
        var g = ScanPipelineFolder.MmPerPx;
        var expectedW = Math.Ceiling(((e.AMax - e.AMin) / g) - 1e-6);
        var expectedH = Math.Ceiling(((e.BMax - e.BMin) / g) - 1e-6);
        if (Math.Abs(source.Width - expectedW) > 2 || Math.Abs(source.Height - expectedH) > 2)
        {
            throw new InvalidOperationException(
                $"facet-{facet.Id}.jpg is {source.Width}×{source.Height} px, the wall model's facet needs {expectedW}×{expectedH}: "
                + "the scan was processed with another wall model.");
        }

        var bounds = new PlaneRectMm(e.AMin, e.AMin + (source.Width * g), e.BMax - (source.Height * g), e.BMax);
        var scale = Math.Min(Math.Min(1.0, g / mmPerPx), maxSidePx / (double)Math.Max(source.Width, source.Height));
        var w = Math.Max(1, (int)Math.Round(source.Width * scale));
        var h = Math.Max(1, (int)Math.Round(source.Height * scale));
        using var scaled = source.Resize(new SKImageInfo(w, h), new SKSamplingOptions(SKCubicResampler.Mitchell));
        using var image = SKImage.FromBitmap(scaled);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
        return new ScanOrthoImage(facet.Id, data.ToArray(), w, h, bounds);
    }

    /// <summary>The facet coordinates (mm) of a point given as fractions of this image.</summary>
    public (double A, double B) PlaneMm(double x, double y) =>
        (Bounds.AMin + (x * (Bounds.AMax - Bounds.AMin)), Bounds.BMax - (y * (Bounds.BMax - Bounds.BMin)));
}
