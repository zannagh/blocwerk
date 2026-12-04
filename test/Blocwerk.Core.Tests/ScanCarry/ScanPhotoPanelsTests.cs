// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Capture.ScanImport;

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
}
