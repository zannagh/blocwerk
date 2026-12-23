// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Capture.ScanImport.Viewer;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.ScanImport.Viewer;

/// <summary>
/// A scan's zoom data stored with the update it came with: shown once the update is applied, gone with a discard, replaced
/// cleanly by a later scan, and all or nothing when something fails.
/// </summary>
public sealed class ScanViewerImportTests
{
    private static readonly byte[] PhotoA = [4, 5, 6];
    private static readonly byte[] PhotoB = [7, 8, 9];

    [Fact]
    public async Task TheTiles_ShowOnlyOnceTheUpdateIsApplied_WithTheCameraFacesAndTheMesh()
    {
        using var s = await ScanViewerScenario.CreateAsync();
        await s.StageAsync(PhotoA);

        var result = await s.ImportAsync(new ViewerFolderBuilder(PhotoA).Write(s.Folder));

        Assert.Equal(["IMG_A"], result.Photos);
        Assert.Equal((3, 2), (result.Tiles, result.Chunks));
        var tile = Hex(ViewerFolderBuilder.TileBytes("IMG_A", "1", "1_0"));
        Assert.Null(await s.ReadAsync());
        Assert.Null(await s.ServeAsync(tile));
        Assert.Null(await s.ServeAsync(Hex(ViewerFolderBuilder.ChunkBytes(0))));

        await s.ApplyAsync();

        var document = (await s.ReadAsync())!;
        var panel = Assert.Single(document.Panels);
        Assert.Equal(Hex(PhotoA), panel.PhotoSha);
        Assert.Equal(tile, panel.Levels["1"]["1_0"]);
        Assert.Equal(new double?[] { 1.4, 6.2, null }, panel.Camera!.Faces!.Select(f => f.ErrorPx));
        Assert.Equal(new[] { true, false, false }, panel.Camera.Faces!.Select(f => f.Lens));
        Assert.Equal(new double[] { 500, 0, -50 }, document.Mesh!.Chunks[1].Min);
        Assert.Equal(ViewerFolderBuilder.TileBytes("IMG_A", "1", "1_0"), await s.ServeAsync(tile));
        Assert.Equal(ViewerFolderBuilder.ChunkBytes(1), await s.ServeAsync(document.Mesh.Chunks[1].Sha));
    }

    [SkippableTheory]
    [Trait("Db", "Postgres")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALaterScan_ReplacesTheLiveMesh_WhenItsUpdateIsApplied_AndTheEarlierStaysAsAVersion(bool postgres)
    {
        Skip.If(postgres && !PostgresTestDatabase.Enabled, PostgresTestDatabase.SkipReason);
        using var s = await ScanViewerScenario.CreateAsync(postgres ? PostgresTestDatabase.Create() : null);
        await ImportAndApplyAsync(s, PhotoA, 64);

        await ImportAndApplyAsync(s, PhotoB, 128);

        var document = (await s.ReadAsync())!;
        Assert.Equal(Hex(PhotoB), Assert.Single(document.Panels).PhotoSha);
        Assert.Equal(128, document.Mesh!.TextureWidth);
        await using var db = s.Harness.CreateContext();
        Assert.Equal(new[] { 64, 128 }, (await db.WallScanMeshes.Select(m => m.TextureWidth).ToListAsync()).Order());
    }

    [Fact]
    public async Task ADiscardedUpdate_ShowsNothing_AndTheSweepTakesItsMeshAndFiles()
    {
        using var s = await ScanViewerScenario.CreateAsync();
        await ImportAndApplyAsync(s, PhotoA, 64);
        await s.StageAsync(PhotoB);
        await s.ImportAsync(new ViewerFolderBuilder(PhotoB).Change(m => m["mesh"]!["textureWidth"] = 128).Write(s.Folder));

        await s.DiscardAsync();

        var document = (await s.ReadAsync())!;
        Assert.Equal(Hex(PhotoA), Assert.Single(document.Panels).PhotoSha);
        Assert.Equal(64, document.Mesh!.TextureWidth);
        await s.SweepAsync();
        await using var db = s.Harness.CreateContext();
        Assert.Single(await db.WallScanMeshes.ToListAsync());
        Assert.Single(await db.WallScanZooms.ToListAsync());
        Assert.Equal((await s.ReferencedFilesAsync()).Order(), s.StoredFiles().Order());
    }

    [Fact]
    public async Task ASecondRun_ReplacesTheFirst_AndDeletesItsFiles()
    {
        using var s = await ScanViewerScenario.CreateAsync();
        await s.StageAsync(PhotoA);
        await s.ImportAsync(new ViewerFolderBuilder(PhotoA).Write(s.Folder));

        await s.ImportAsync(new ViewerFolderBuilder(PhotoA).Write(s.Folder));

        await using var db = s.Harness.CreateContext();
        Assert.Single(await db.WallScanZooms.ToListAsync());
        Assert.Single(await db.WallScanMeshes.ToListAsync());
        var stored = await db.WallScanFiles.Select(f => f.StoredPath).ToListAsync();
        Assert.Equal(6, stored.Count);
        Assert.Equal(stored.Order(), s.StoredFiles().Order());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(6)]
    public async Task AFailedWrite_LeavesNoRowAndNoFile_AndDiscardsTheUpdate(int failAt)
    {
        using var s = await ScanViewerScenario.CreateAsync(files: store => new FailingCaptureFileStore(store, failAt));
        await s.StageAsync(PhotoA);

        await Assert.ThrowsAsync<IOException>(() => s.ImportAsync(new ViewerFolderBuilder(PhotoA).Write(s.Folder)));

        await AssertNothingStoredAndDiscardedAsync(s);
    }

    [Fact]
    public async Task TilesMadeForAnotherPhoto_AreRefused_AndTheUpdateIsDiscarded()
    {
        using var s = await ScanViewerScenario.CreateAsync();
        await s.StageAsync(PhotoA);

        var refusal = await Assert.ThrowsAsync<UserFacingException>(() => s.ImportAsync(new ViewerFolderBuilder(PhotoB).Write(s.Folder)));

        Assert.StartsWith(ScanViewerImporter.OtherPhoto, refusal.Message);
        await AssertNothingStoredAndDiscardedAsync(s);
    }

    [Fact]
    public async Task APhotoUpdate_IsNeitherUsedNorDiscarded()
    {
        using var s = await ScanViewerScenario.CreateAsync();
        await s.Wall.Service.StageAsync(s.WallId, [new Services.BigUpdatePhoto(PhotoA, "image/jpeg", 0, 0)]);

        await Assert.ThrowsAsync<UserFacingException>(() => s.ImportAsync(new ViewerFolderBuilder(PhotoA).Write(s.Folder)));

        await using var db = s.Harness.CreateContext();
        Assert.NotNull(await WallUpdateSessions.FindOpenAsync(db, s.WallId));
        Assert.Empty(await db.WallScanFiles.ToListAsync());
    }

    [Fact]
    public async Task APhotoOfAPanelTheUpdateDoesNotFill_IsSkipped()
    {
        using var s = await ScanViewerScenario.CreateAsync();
        await s.StageAsync(PhotoA);

        var result = await s.ImportAsync(new ViewerFolderBuilder(PhotoB, col: 1).Write(s.Folder));

        Assert.Empty(result.Photos);
        Assert.Equal(["IMG_A"], result.SkippedPhotos);
        Assert.Equal(2, result.Chunks);
    }

    private static string Hex(byte[] bytes) => ContentHash.ToHex(ContentHash.Of(bytes))!;

    private static async Task ImportAndApplyAsync(ScanViewerScenario s, byte[] photo, int textureWidth)
    {
        await s.StageAsync(photo);
        await s.ImportAsync(new ViewerFolderBuilder(photo).Change(m => m["mesh"]!["textureWidth"] = textureWidth).Write(s.Folder));
        await s.ApplyAsync();
    }

    private static async Task AssertNothingStoredAndDiscardedAsync(ScanViewerScenario s)
    {
        await using var db = s.Harness.CreateContext();
        Assert.Empty(await db.WallScanZooms.ToListAsync());
        Assert.Empty(await db.WallScanMeshes.ToListAsync());
        Assert.Empty(await db.WallScanFiles.ToListAsync());
        Assert.Empty(s.StoredFiles());
        Assert.Null(await WallUpdateSessions.FindOpenAsync(db, s.WallId));
        Assert.Empty(await db.WallPanels.Where(p => p.StagedPhoto != null).ToListAsync());
    }
}
