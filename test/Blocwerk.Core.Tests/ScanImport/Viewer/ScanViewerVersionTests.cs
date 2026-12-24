// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Capture.ScanImport.Viewer;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.ScanImport.Viewer;

/// <summary>
/// The scan meshes as versions of an update: undoing a later scan brings the earlier one back with its photos, the sweep
/// takes only what can never show again, and an update that closes while its zoom data is stored refuses that data.
/// </summary>
public sealed class ScanViewerVersionTests
{
    private static readonly byte[] PhotoA = [4, 5, 6];
    private static readonly byte[] PhotoB = [7, 8, 9];

    [SkippableTheory]
    [Trait("Db", "Postgres")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UndoingALaterScan_ShowsTheEarlierPhotosAndMeshAgain(bool postgres)
    {
        Skip.If(postgres && !PostgresTestDatabase.Enabled, PostgresTestDatabase.SkipReason);
        using var s = await ScanViewerScenario.CreateAsync(postgres ? PostgresTestDatabase.Create() : null);
        await ImportAndApplyAsync(s, PhotoA, 64);
        await ImportAndApplyAsync(s, PhotoB, 128, "IMG_B");

        await s.UndoAsync();

        var document = (await s.ReadAsync())!;
        var panel = Assert.Single(document.Panels);
        Assert.Equal(Hex(PhotoA), panel.PhotoSha);
        var tile = ViewerFolderBuilder.TileBytes("IMG_A", "1", "1_0");
        Assert.Equal(Hex(tile), panel.Levels["1"]["1_0"]);
        Assert.Equal(tile, await s.ServeAsync(Hex(tile)));
        Assert.Equal(64, document.Mesh!.TextureWidth);
        Assert.Equal(ViewerFolderBuilder.ChunkBytes(1), await s.ServeAsync(document.Mesh.Chunks[1].Sha));
    }

    [Fact]
    public async Task AfterAnUndo_TheSweepTakesTheUndoneMeshAndItsFiles_AndKeepsTheEarlierOne()
    {
        using var s = await ScanViewerScenario.CreateAsync();
        await ImportAndApplyAsync(s, PhotoA, 64);
        await ImportAndApplyAsync(s, PhotoB, 128, "IMG_B");
        await s.UndoAsync();

        await s.SweepAsync();

        await using var db = s.Harness.CreateContext();
        Assert.Equal(64, (await db.WallScanMeshes.SingleAsync()).TextureWidth);
        Assert.Equal(64, (await s.ReadAsync())!.Mesh!.TextureWidth);
        Assert.Equal((await s.ReferencedFilesAsync()).Order(), s.StoredFiles().Order());
    }

    [Fact]
    public async Task AnUpdateDiscardedWhileItsFilesAreWritten_RefusesTheZoomData_AndLeavesNothing()
    {
        Func<Task> hook = () => Task.CompletedTask;
        using var s = await ScanViewerScenario.CreateAsync(files: store => new HookedCaptureFileStore(store, 3, () => hook()));
        hook = s.DiscardAsync;
        await s.StageAsync(PhotoA);

        await Assert.ThrowsAsync<ScanViewerUpdateClosedException>(() => s.ImportAsync(new ViewerFolderBuilder(PhotoA).Write(s.Folder)));

        await AssertNothingStoredAsync(s);
        await using var db = s.Harness.CreateContext();
        Assert.Null(await WallUpdateSessions.FindOpenAsync(db, s.WallId));
    }

    [Fact]
    public async Task AnUpdateAppliedWhileItsFilesAreWritten_RefusesTheZoomData_AndStaysApplied()
    {
        Func<Task> hook = () => Task.CompletedTask;
        using var s = await ScanViewerScenario.CreateAsync(files: store => new HookedCaptureFileStore(store, 3, () => hook()));
        hook = s.ApplyAsync;
        await s.StageAsync(PhotoA);

        await Assert.ThrowsAsync<ScanViewerUpdateClosedException>(() => s.ImportAsync(new ViewerFolderBuilder(PhotoA).Write(s.Folder)));

        await AssertNothingStoredAsync(s);
        await using var db = s.Harness.CreateContext();
        Assert.Contains(await db.WallPanels.Where(p => p.WallId == s.WallId).Select(p => p.PhotoSha256).ToListAsync(), sha => ContentHash.Same(sha, ContentHash.Of(PhotoA)));
    }

    private static string Hex(byte[] bytes) => ContentHash.ToHex(ContentHash.Of(bytes))!;

    private static async Task ImportAndApplyAsync(ScanViewerScenario s, byte[] photo, int textureWidth, string name = "IMG_A")
    {
        await s.StageAsync(photo);
        await s.ImportAsync(new ViewerFolderBuilder(photo, name).Change(m => m["mesh"]!["textureWidth"] = textureWidth).Write(s.Folder));
        await s.ApplyAsync();
    }

    private static async Task AssertNothingStoredAsync(ScanViewerScenario s)
    {
        await using var db = s.Harness.CreateContext();
        Assert.Empty(await db.WallScanZooms.ToListAsync());
        Assert.Empty(await db.WallScanMeshes.ToListAsync());
        Assert.Empty(await db.WallScanFiles.ToListAsync());
        Assert.Empty(s.StoredFiles());
    }
}
