// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.ScanImport;
using Blocwerk.Core.Capture.ScanImport.Viewer;
using Blocwerk.Core.Data;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.ScanImport.Viewer;

/// <summary>
/// The whole scan update (<see cref="ScanUpdateImporter"/>) with a viewer folder: the zoom data is staged with the photos,
/// and a viewer folder that does not belong to them, or is broken, refuses the update before anything is staged.
/// </summary>
public sealed class ScanUpdateImporterViewerTests
{
    private static readonly byte[] PhotoA = [4, 5, 6];
    private static readonly byte[] PhotoB = [7, 8, 9];

    [Fact]
    public async Task TheViewerFolder_IsStagedWithThePhotos_AndShowsOnlyOnceApplied()
    {
        using var s = await ScanViewerScenario.CreateAsync();
        var root = Pipeline(s, new ViewerFolderBuilder(PhotoA), PhotoA);

        await Importer(s).ImportAsync(s.WallId, root, Positions, s.Wall.Service, s.Harness.Owner.Id, CancellationToken.None);

        await using var db = s.Harness.CreateContext();
        var zoom = await db.WallScanZooms.SingleAsync();
        Assert.NotNull((await db.WallPanels.SingleAsync(p => p.Id == zoom.PanelId)).StagedPhoto);
        Assert.Equal(1, await db.WallScanMeshes.CountAsync());
        Assert.Null(await s.ReadAsync());
    }

    [Theory]
    [InlineData("made for another photo")]
    [InlineData("a tile missing")]
    public async Task AViewerFolderThatDoesNotFit_RefusesTheUpdate_BeforeAnythingIsStaged(string broken)
    {
        using var s = await ScanViewerScenario.CreateAsync();
        var root = Pipeline(s, new ViewerFolderBuilder(broken == "made for another photo" ? PhotoB : PhotoA), PhotoA);
        if (broken == "a tile missing")
        {
            File.Delete(Path.Combine(root, "viewer", "tiles", "IMG_A", "x1", "1_0.webp"));
        }

        await Assert.ThrowsAsync<UserFacingException>(
            () => Importer(s).ImportAsync(s.WallId, root, Positions, s.Wall.Service, s.Harness.Owner.Id, CancellationToken.None));

        await using var db = s.Harness.CreateContext();
        Assert.Null(await WallUpdateSessions.FindOpenAsync(db, s.WallId));
        Assert.Empty(await db.WallRefreshes.ToListAsync());
        Assert.Empty(await db.WallScanFiles.ToListAsync());
        Assert.Empty(s.StoredFiles());
    }

    private static IReadOnlyDictionary<string, (int Col, int Row)> Positions => new Dictionary<string, (int Col, int Row)> { ["IMG_A"] = (0, 0) };

    private static ScanUpdateImporter Importer(ScanViewerScenario s) => new(s.Harness.DbContextFactory, new WallRefreshQueue(), s.Importer, new ScanPointCloud(s.Harness.DbContextFactory, s.Store));

    /// <summary>A pipeline output: the viewer folder, the photo with its camera, and the model's place in the scan world.</summary>
    private static string Pipeline(ScanViewerScenario s, ViewerFolderBuilder viewer, byte[] photo)
    {
        var root = viewer.Write(s.Folder);
        Directory.CreateDirectory(Path.Combine(root, "photos"));
        Directory.CreateDirectory(Path.Combine(root, "ortho"));
        File.WriteAllBytes(Path.Combine(root, "photos", "IMG_A.jpg"), photo);
        File.WriteAllText(Path.Combine(root, "photos", "photos.json"), """
            {"photos": {"IMG_A": {"camera": {"R": [1,0,0,0,1,0,0,0,1], "t": [0,0,3], "f": 1000, "cx": 1500, "cy": 1000,
              "k1": 0, "k2": 0, "width": 3000, "height": 2000}}}}
            """);
        File.WriteAllText(Path.Combine(root, "ortho", "facets-world.json"), """{"model_to_world": [[1,0,0,0],[0,1,0,0],[0,0,1,0]]}""");
        return root;
    }
}
