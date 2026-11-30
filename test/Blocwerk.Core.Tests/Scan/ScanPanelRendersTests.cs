// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.ScanImport;
using Blocwerk.Core.Geometry;
using SkiaSharp;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>Perspective panel renders of the scan import: panels.json is read, and a pixel lands on the facet it shows.</summary>
public sealed class ScanPanelRendersTests : IDisposable
{
    // Two facets: a vertical wall (y = 0 plane, a along x, b up z) and a box further out at y = -500.
    private const string Model = """
        {"version": 1, "units": "mm", "segments": [
          {"index": 0, "name": "wall", "facets": [{"id": "0", "origin": [0, 0, 0], "u": [1, 0, 0], "v": [0, 0, 1],
            "normal": [0, -1, 0], "extentMm": {"aMin": 0, "aMax": 4000, "bMin": 0, "bMax": 3000}}]},
          {"index": 1, "name": "box", "facets": [{"id": "1", "origin": [1500, -500, 0], "u": [1, 0, 0], "v": [0, 0, 1],
            "normal": [0, -1, 0], "extentMm": {"aMin": 0, "aMax": 1000, "bMin": 0, "bMax": 1200}}]}],
         "markers": []}
        """;

    // A 1000×750 camera 3 m in front of x = 2000 at 1.5 m, looking along +y (into the wall), image y down = world -z.
    private const string Panels = """
        {"version": 1, "frame": "wall model mm", "panels": {"panel-0-0": {"col": 0, "row": 0, "width": 1000, "height": 750,
          "params": [800, 500, 375, 0, 0], "R": [1, 0, 0, 0, 0, -1, 0, 1, 0], "t": [-2000, 1500, 3000]}}}
        """;

    private readonly string dir = Path.Combine(Path.GetTempPath(), "scan-panels-" + Guid.NewGuid().ToString("N"));

    public ScanPanelRendersTests()
    {
        Directory.CreateDirectory(Path.Combine(dir, "panels"));
        File.WriteAllText(Path.Combine(dir, "panels", "panels.json"), Panels);
        using var bitmap = new SKBitmap(1000, 750);
        using var data = SKImage.FromBitmap(bitmap).Encode(SKEncodedImageFormat.Jpeg, 80);
        File.WriteAllBytes(Path.Combine(dir, "panels", "panel-0-0.jpg"), data.ToArray());
    }

    [Fact]
    public void TheImageCentre_LandsOnTheWallInFrontOfTheCamera_AtCameraHeight()
    {
        var panel = Assert.Single(ScanPanelRenders.Load(new ScanPipelineFolder(dir), WallGeometryDocument.Parse(Model)!)!);

        var at = panel.Locate(0.5, 0.5);

        Assert.Equal((0, 0), (panel.Col, panel.Row));
        Assert.Equal("0", at!.FacetId);
        Assert.Equal(2000, at.A, 6);
        Assert.Equal(1500, at.B, 6);
    }

    [Fact]
    public void APixelOnTheBoxInFront_LandsOnTheBox_NotTheWallBehindIt()
    {
        var panel = ScanPanelRenders.Load(new ScanPipelineFolder(dir), WallGeometryDocument.Parse(Model)!)![0];

        // Toward the box's middle at 1 m height, 2.5 m away: y = 375 + 800·500/2500 (the wall behind it is hit at 0.9 m).
        var at = panel.Locate(0.5, (375 + (800 * 500 / 2500.0)) / 750);

        Assert.Equal("1", at!.FacetId);
        Assert.Equal(500, at.A, 6);
        Assert.Equal(1000, at.B, 6);
    }

    [Fact]
    public void WithoutPanelsJson_ThereAreNoRenders()
    {
        Assert.Null(ScanPanelRenders.Load(new ScanPipelineFolder(Path.GetTempPath()), WallGeometryDocument.Parse(Model)!));
    }

    public void Dispose()
    {
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
