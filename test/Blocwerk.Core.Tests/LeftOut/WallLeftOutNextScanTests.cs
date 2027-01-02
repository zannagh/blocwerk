// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Corrections;
using Blocwerk.Core.Capture.ScanImport;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Tests.ScanCarry;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.LeftOut;

/// <summary>
/// The next update from a scan puts photos and holds on an added surface: a made-up result whose one photo looks at the
/// middle of the piece "u0" from 3 m, taken through the real update import.
/// </summary>
public sealed class WallLeftOutNextScanTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), "bwk-left-out-scan", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AHoldSeenOnThePiece_IsPlacedOnIt_OnceItWasAdded(bool added)
    {
        using var h = new WallTestHarness();
        var w = await ScanUpdateWall.SeedAsync(h);
        await using (var seed = h.CreateContext())
        {
            (await seed.WallGeometryModels.SingleAsync(m => m.Id == w.ModelId)).Json = LeftOutScenario.Model;
            await seed.SaveChangesAsync();
        }

        if (added)
        {
            await GeometryCorrectionFixture.Service(h, new CorrectionFollowUpQueue()).AddAsync(w.WallId, "u0", w.ModelId);
        }

        w.Detections([(0.5, 0.5)]);
        var settings = new BlocwerkSettings();
        settings.WallImage.StoragePath = Path.Combine(dir, "store");
        var files = new FileSystemCaptureFileStore(settings);
        var importer = new ScanUpdateImporter(
            h.DbContextFactory, new WallRefreshQueue(), new Capture.ScanImport.Viewer.ScanViewerImporter(h.DbContextFactory, files),
            new ScanPointCloud(h.DbContextFactory, files));

        await importer.ImportAsync(
            w.WallId, Pipeline(), new Dictionary<string, (int Col, int Row)> { ["IMG_A"] = (0, 0) }, w.Service, h.Owner.Id, CancellationToken.None);

        await using var db = h.CreateContext();
        var staged = await db.Holds.SingleAsync(x => x.WallId == w.WallId && x.Generation == 3);
        Assert.Equal(added, staged.FacetId == "u0");
        if (added)
        {
            Assert.Equal((500d, 1000d), (Math.Round(staged.PlaneAMm!.Value), Math.Round(staged.PlaneBMm!.Value)));
        }
    }

    private string Pipeline()
    {
        var root = Path.Combine(dir, "out");
        Directory.CreateDirectory(Path.Combine(root, "photos"));
        Directory.CreateDirectory(Path.Combine(root, "ortho"));
        File.WriteAllBytes(Path.Combine(root, "photos", "IMG_A.jpg"), [4, 5, 6]);
        File.WriteAllText(Path.Combine(root, "photos", "photos.json"), """
            {"photos": {"IMG_A": {"camera": {"R": [-0.5,0.866,0,0,0,-1,-0.866,-0.5,0], "t": [2.0,1.0,5.598], "f": 1000,
              "cx": 1500, "cy": 1000, "k1": 0, "k2": 0, "width": 3000, "height": 2000}}}}
            """);
        File.WriteAllText(Path.Combine(root, "ortho", "facets-world.json"), """{"model_to_world": [[1,0,0,0],[0,1,0,0],[0,0,1,0],[0,0,0,1]]}""");
        return root;
    }
}
