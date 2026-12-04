// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.ScanImport;
using Blocwerk.Core.Geometry;
using SkiaSharp;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>The experimental scan pipeline import: orthophoto grid, mesh placement and the stored glTF.</summary>
public sealed class ScanPipelineImportTests : IDisposable
{
    // A 45° overhang facet: u along x, v up and out of the wall.
    private static readonly WallGeometryFacet Facet = new()
    {
        Id = "0",
        Origin = [10, 20, 30],
        U = [1, 0, 0],
        V = [0, -Math.Sqrt(0.5), Math.Sqrt(0.5)],
        ExtentMm = new PlaneRectMm(-50, 950, -20, 480),
    };

    private readonly string dir = Path.Combine(Path.GetTempPath(), "scan-import-" + Guid.NewGuid().ToString("N"));

    public ScanPipelineImportTests()
    {
        Directory.CreateDirectory(Path.Combine(dir, "ortho"));
        Directory.CreateDirectory(Path.Combine(dir, "web"));
        Directory.CreateDirectory(Path.Combine(dir, "store"));
    }

    [Fact]
    public void AnImportedPanel_IsAtTheCopiedWallsGeneration()
    {
        var wall = new Blocwerk.Core.Entities.Wall { Name = "copy", CurrentGeneration = 7 };

        var panel = ScanPipelineImporter.NewPanel(wall, new ScanPanelSource(-1, 0, [1, 2, 3], (_, _) => null));

        Assert.Equal((7, -1, 0, wall.Id), (panel.Generation, panel.Col, panel.Row, panel.WallId));
    }

    [Fact]
    public void AnOrthophoto_CoversTheFacetFromAMinAndBMax_AndIsScaledToTheAskedSampling()
    {
        var path = WriteJpeg("ortho/facet-0.jpg", 2000, 1000);   // 1000 × 500 mm at 0.5 mm/px

        var image = ScanOrthoImage.Load(path, Facet, mmPerPx: 1.0, maxSidePx: 6000);

        Assert.Equal((1000, 500), (image.WidthPx, image.HeightPx));
        Assert.Equal(new PlaneRectMm(-50, 950, -20, 480), image.Bounds);
        Assert.Equal((-50.0, 480.0), image.PlaneMm(0, 0));
        Assert.Equal((450.0, 230.0), image.PlaneMm(0.5, 0.5));
    }

    [Fact]
    public void AnOrthophotoOfAnotherWallModel_IsRefused()
    {
        var path = WriteJpeg("ortho/facet-0.jpg", 1500, 1000);

        Assert.Throws<InvalidOperationException>(() => ScanOrthoImage.Load(path, Facet, 1.0, 6000));
    }

    [Fact]
    public void TheMeshFrame_MapsMetresFromTheFacetCornerToWallMillimetres()
    {
        var m = ScanMeshFiles.PlacementMatrix(Facet);

        // (0,0,0) is the facet's (aMin, bMin) corner; one metre along x is 1000 mm along u.
        var corner = Apply(m, 0, 0, 0);
        Assert.Equal(10 - 50, corner[0], 6);
        Assert.Equal(20 + (20 * Math.Sqrt(0.5)), corner[1], 6);
        Assert.Equal(30 - (20 * Math.Sqrt(0.5)), corner[2], 6);
        Assert.Equal(corner[0] + 1000, Apply(m, 1, 0, 0)[0], 6);

        // z is out of the wall (u × v), toward the climber under the overhang.
        var outward = Apply(m, 0, 0, 0.001);
        Assert.True(outward[1] < corner[1] && outward[2] < corner[2]);
    }

    [Fact]
    public async Task TheStoredGltf_KeepsItsBufferAndTextureNextToTheMeshRoute_AndIsPlaced()
    {
        var gltf = """
            {"asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[0]}],"nodes":[{"mesh":0}],"meshes":[],
             "images":[{"uri":"mesh-texture.jpg"}],"buffers":[{"byteLength":3,"uri":"data:application/octet-stream;base64,AQID"}]}
            """;
        await File.WriteAllTextAsync(Path.Combine(dir, "web", "mesh.gltf.json"), gltf);
        WriteJpeg("web/mesh-texture.jpg", 4, 4);
        var store = new FileSystemCaptureFileStore(new Configuration.BlocwerkSettings { WallImage = { StoragePath = Path.Combine(dir, "store") } });
        var modelId = Guid.NewGuid();

        await ScanMeshFiles.StoreAsync(store, new ScanPipelineFolder(dir), Guid.NewGuid(), modelId, Facet, CancellationToken.None);

        var stored = JsonNode.Parse(await File.ReadAllTextAsync(store.ResolvePhysicalPath(ScanMeshFiles.GltfName(modelId))!))!;
        Assert.Equal("mesh/buffer", (string?)stored["buffers"]![0]!["uri"]);
        Assert.Equal("mesh/texture", (string?)stored["images"]![0]!["uri"]);
        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(store.ResolvePhysicalPath(ScanMeshFiles.BufferName(modelId))!));
        var root = stored["nodes"]![1]!;
        Assert.Equal(16, root["matrix"]!.AsArray().Count);
        Assert.Equal(1, (int)stored["scenes"]![0]!["nodes"]![0]!);
        Assert.True(ScanMeshFiles.Exists(store, modelId));
    }

    public void Dispose()
    {
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static double[] Apply(double[] m, double x, double y, double z) =>
        [(m[0] * x) + (m[4] * y) + (m[8] * z) + m[12], (m[1] * x) + (m[5] * y) + (m[9] * z) + m[13], (m[2] * x) + (m[6] * y) + (m[10] * z) + m[14]];

    private string WriteJpeg(string relative, int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.BurlyWood);
        using var data = SKImage.FromBitmap(bitmap).Encode(SKEncodedImageFormat.Jpeg, 80);
        var path = Path.Combine(dir, relative);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }
}
