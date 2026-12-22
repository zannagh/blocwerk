// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Capture.ScanImport;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.ScanCarry;

/// <summary>A scan photo's camera, turned from the scan world (metres) into the wall model (millimetres).</summary>
public class ScanPhotoPanelsTests
{
    [Fact]
    public void TheCamera_SeesAModelPoint_WhereTheScanWorldCameraDoes()
    {
        // Model to world: a quarter turn about z and a move. World camera: 2 m in front, looking along -z rotated to +z.
        double[] m = [0, -1, 0, 0.5, 1, 0, 0, -0.2, 0, 0, 1, 0.1, 0, 0, 0, 1];
        using var doc = JsonDocument.Parse("""
            {"R":[1,0,0,0,1,0,0,0,1],"t":[0.1,0.2,2],"f":1000,"cx":500,"cy":400,"k1":0,"k2":0,"width":1000,"height":800}
            """);

        var camera = ScanPhotoPanels.Camera("p", doc.RootElement, m);

        // Model (300, 100, 50) mm is world (0.4, 0.1, 0.15) m, camera (0.5, 0.3, 2.15) m, i.e. mm times 1000.
        double[] p = [300, 100, 50];
        var seen = Enumerable.Range(0, 3).Select(i => (camera.R[i * 3] * p[0]) + (camera.R[(i * 3) + 1] * p[1]) + (camera.R[(i * 3) + 2] * p[2]) + camera.T[i]).ToArray();
        Assert.Equal(500, seen[0], 6);
        Assert.Equal(300, seen[1], 6);
        Assert.Equal(2150, seen[2], 6);
    }

    /// <summary>A scan can be placed a little larger or smaller than the model; the camera still stands where it was taken.</summary>
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.01)]
    [InlineData(0.97)]
    public void APlacementsSize_MovesNeitherTheCameraNorWhatItSees(double size)
    {
        // Model to world: a quarter turn about z, the size and a move.
        double[] m = [0, -size, 0, 0.5, size, 0, 0, -0.2, 0, 0, size, 0.1, 0, 0, 0, 1];
        using var doc = JsonDocument.Parse("""
            {"R":[1,0,0,0,1,0,0,0,1],"t":[0.1,0.2,4],"f":1000,"cx":500,"cy":400,"k1":0,"k2":0,"width":1000,"height":800}
            """);
        double[] point = [300, 100, 50];
        double[] world = [0.5 - (size * 0.1), (size * 0.3) - 0.2, (size * 0.05) + 0.1];
        double[] inCamera = [world[0] + 0.1, world[1] + 0.2, world[2] + 4];

        var camera = ScanPhotoPanels.Camera("p", doc.RootElement, m);

        // The scan's camera is at world (-0.1, -0.2, -4) m; back through the placement, that is its place in the model.
        double[] centre = [0, 600 / size, -4100 / size];
        Assert.All(Enumerable.Range(0, 3), i => Assert.Equal(centre[i], camera.Centre[i], 6));
        var (x, y) = camera.Project(point)!.Value;
        Assert.Equal((1000 * inCamera[0] / inCamera[2]) + 500, x, 6);
        Assert.Equal((1000 * inCamera[1] / inCamera[2]) + 400, y, 6);

        // The way along the pixel's ray, in model millimetres, leads back to the point.
        var way = 1000 * Math.Sqrt(inCamera.Sum(v => v * v)) / size;
        var ray = camera.RayDirection(x, y);
        Assert.All(Enumerable.Range(0, 3), i => Assert.Equal(point[i], camera.Centre[i] + (way * ray[i]), 6));
    }

    [Fact]
    public void AMirroredPlacement_IsRefused()
    {
        using var doc = JsonDocument.Parse("""
            {"R":[1,0,0,0,1,0,0,0,1],"t":[0,0,2],"f":1000,"cx":500,"cy":400,"k1":0,"k2":0,"width":1000,"height":800}
            """);

        Assert.Throws<UserFacingException>(() => ScanPhotoPanels.Camera("p", doc.RootElement, [-1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]));
    }
}
