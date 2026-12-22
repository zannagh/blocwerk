// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Buffers.Binary;
using Blocwerk.Core.Capture.ScanImport;
using Blocwerk.Core.Geometry;
using Blocwerk.Core.Geometry.Footprints;
using Blocwerk.Core.Geometry.View3D;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>A place in a scan photo lands on the face the scan's surface is at, not on the first one its ray crosses.</summary>
public sealed class ScanSurfaceDistancesTests : IDisposable
{
    // The wall (y = 0), a box in front of it (y = -500) and a face that looks away from the camera (y = -1000, normal +y).
    private const string Model = """
        {"version": 1, "units": "mm", "segments": [
          {"index": 0, "name": "wall", "facets": [{"id": "wall", "origin": [0, 0, 0], "u": [1, 0, 0], "v": [0, 0, 1],
            "normal": [0, -1, 0], "extentMm": {"aMin": 0, "aMax": 4000, "bMin": 0, "bMax": 3000}}]},
          {"index": 1, "name": "box", "facets": [{"id": "box", "origin": [1500, -500, 0], "u": [1, 0, 0], "v": [0, 0, 1],
            "normal": [0, -1, 0], "extentMm": {"aMin": 0, "aMax": 1000, "bMin": 0, "bMax": 1200}}]},
          {"index": 2, "name": "back", "facets": [{"id": "back", "origin": [3000, -1000, 0], "u": [1, 0, 0], "v": [0, 0, 1],
            "normal": [0, 1, 0], "extentMm": {"aMin": 0, "aMax": 1000, "bMin": 0, "bMax": 3000}}]}],
         "markers": []}
        """;

    // 3 m in front of the wall at x = 2000, z = 1500, looking into it.
    private static readonly SolvedCamera Camera =
        new("p", 1000, 750, [800, 0, 500, 0, 800, 375, 0, 0, 1], [0, 0, 0, 0], [1, 0, 0, 0, 0, -1, 0, 1, 0], [-2000, 1500, 3000]);

    private readonly string dir = Path.Combine(Path.GetTempPath(), "scan-dist-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void AHoldThatStandsOut_GoesStraightOntoItsFace_NotWhereTheRayMeetsIt()
    {
        // 200 mm in front of the wall at (2800, 1500): the ray behind it meets the wall further out.
        var (px, py) = Camera.Project([2800, -200, 1500])!.Value;

        var at = Locate(px, py, Grid(Distance(2800, -200, 1500)))!;

        Assert.Equal("wall", at.FacetId);
        Assert.Equal(2800, at.A, 0);
        Assert.Equal(1500, at.B, 0);
        Assert.Equal(2857, Locate(px, py, null)!.A, 0);
    }

    [Fact]
    public void WhereTheScanShowsTheWall_AFaceTheRayCrossesFirstIsNotIt()
    {
        // The model's box reaches into the ray, but the scan's surface there is the wall's.
        var (px, py) = Camera.Project([2000, 0, 900])!.Value;

        Assert.Equal("box", Locate(px, py, null)!.FacetId);
        Assert.Equal("wall", Locate(px, py, Grid(Distance(2000, 0, 900)))!.FacetId);
    }

    [Fact]
    public void AFaceSeenFromBehind_NeverCounts()
    {
        var (px, py) = Camera.Project([3500, 0, 1500])!.Value;

        Assert.Equal("wall", Locate(px, py, null)!.FacetId);
        Assert.Equal("wall", Locate(px, py, Grid(Distance(3300, -1000, 1500)))!.FacetId);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1500)]
    public void WithoutASurfaceAtAFace_TheRayDecides(ushort distance)
    {
        var (px, py) = Camera.Project([1000, 0, 2000])!.Value;

        Assert.Equal(Locate(px, py, null), Locate(px, py, Grid(distance)));
    }

    [Fact]
    public void EachPlaceReadsItsOwnCell_AndNothingOutsideThePhoto()
    {
        var grid = ScanSurfaceDistances.Parse(File(3, 2, 1, 2, 3, 4, 5, 0))!;

        Assert.Equal([1, 2, 3, 4, 5, null], new[] { (0.0, 0.0), (0.5, 0.2), (1.0, 0.49), (0.3, 0.5), (0.5, 1.0), (1.0, 1.0) }.Select(p => grid.At(p.Item1, p.Item2)));
        Assert.Null(grid.At(-0.1, 0.5));
        Assert.Null(grid.At(0.5, 1.1));
        Assert.Null(grid.At(double.NaN, 0.5));
    }

    [Fact]
    public void AMissingFileIsNone_AndABrokenOneIsRefused()
    {
        Directory.CreateDirectory(Path.Combine(dir, "photos"));
        var folder = new ScanPipelineFolder(dir);
        Assert.Null(ScanSurfaceDistances.Load(folder, "p"));

        System.IO.File.WriteAllBytes(Path.Combine(dir, "photos", "p.dist"), File(3, 2, 1, 2, 3, 4, 5, 0));
        Assert.Equal(1, ScanSurfaceDistances.Load(folder, "p")!.At(0, 0));

        System.IO.File.WriteAllBytes(Path.Combine(dir, "photos", "p.dist"), File(3, 2, 1, 2, 3));
        Assert.Contains("photo p", Assert.Throws<UserFacingException>(() => ScanSurfaceDistances.Load(folder, "p")).Message);
        Assert.Null(ScanSurfaceDistances.Parse([]));
        Assert.Null(ScanSurfaceDistances.Parse(File(0, 0)));
    }

    public void Dispose()
    {
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static ScanPlanePoint? Locate(double px, double py, ScanSurfaceDistances? surface)
    {
        var facets = WallGeometryDocument.Parse(Model)!.Segments.SelectMany(s => s.Facets).Select(f => (Facet: f, Frame: FacetFrame.From(f))).ToList();
        return ScanPanelRenders.Locate(Camera, facets, px, py, surface);
    }

    private static ushort Distance(double x, double y, double z) =>
        (ushort)Math.Round(Math.Sqrt(Math.Pow(x - 2000, 2) + Math.Pow(y + 3000, 2) + Math.Pow(z - 1500, 2)));

    private static ScanSurfaceDistances Grid(ushort everywhere) => ScanSurfaceDistances.Parse(File(1, 1, everywhere))!;

    private static byte[] File(ushort columns, ushort rows, params ushort[] cells)
    {
        var file = new byte[8 + (2 * cells.Length)];
        "BWD1"u8.CopyTo(file);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(4), columns);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(6), rows);
        for (var i = 0; i < cells.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(8 + (2 * i)), cells[i]);
        }

        return file;
    }
}
