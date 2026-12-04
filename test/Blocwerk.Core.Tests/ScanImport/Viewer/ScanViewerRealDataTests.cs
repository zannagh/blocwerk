// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Capture.ScanImport.Viewer;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.ScanImport.Viewer;

/// <summary>
/// The real place3-pc scan end to end (<see cref="ScanViewerRealData"/>): its two photos staged as an update of the Attic,
/// its viewer folder (185 tiles, 212 mesh pieces, refitted cameras with faces) stored with them, the update applied, and
/// every file served by its hash.
/// </summary>
public sealed class ScanViewerRealDataTests
{
    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ThePlace3Scan_IsStored_AndServedOnceApplied(bool postgres)
    {
        Skip.If(ScanViewerRealData.Viewer is null || ScanViewerRealData.Photos is null, ScanViewerRealData.SkipReason);
        Skip.If(postgres && !PostgresTestDatabase.Enabled, PostgresTestDatabase.SkipReason);
        var folder = ScanViewerFolder.LoadViewer(ScanViewerRealData.Viewer!)!;
        using var s = await ScanViewerScenario.CreateAsync(postgres ? PostgresTestDatabase.Create() : null);
        await s.StageAsync([.. folder.Manifest.Photos.Select(p => File.ReadAllBytes(Path.Combine(ScanViewerRealData.Photos!, p.Name + ".jpg")))]);

        var result = await s.ImportViewerAsync(folder.Root);
        await s.ApplyAsync();

        Assert.Equal((2, 185, 212), (result.Photos.Count, result.Tiles, result.Chunks));
        var document = (await s.ReadAsync())!;
        Assert.Equal(folder.Manifest.Photos.Select(p => p.PhotoSha256).Order(), document.Panels.Select(p => p.PhotoSha).Order());
        Assert.All(document.Panels, p => Assert.NotNull(p.Camera));
        var side = document.Panels.Single(p => p.PhotoSha == folder.Manifest.Photos[1].PhotoSha256).Camera!.Faces!.Single(f => f.Id == "1");
        Assert.Equal((6.2, false), (side.ErrorPx, side.Lens));
        Assert.Equal((4040, 3648, 212), (document.Mesh!.TextureWidth, document.Mesh.TextureHeight, document.Mesh.Chunks.Count));
        Assert.Equal(folder.Manifest.Mesh!.Chunks[211].Min, document.Mesh.Chunks[211].Min);
        await AssertServedAsync(s, folder, "mesh/texture.jpg");
        await AssertServedAsync(s, folder, "mesh/211.bwm");
        await AssertServedAsync(s, folder, "tiles/IMG_5231/x4/0_0.webp");
        await using var db = s.Harness.CreateContext();
        Assert.Equal(185 + 213, await db.WallScanFiles.CountAsync());
    }

    private static async Task AssertServedAsync(ScanViewerScenario s, ScanViewerFolder folder, string relative)
    {
        var bytes = await File.ReadAllBytesAsync(folder.Resolve(relative));
        Assert.Equal(bytes, await s.ServeAsync(ContentHash.ToHex(ContentHash.Of(bytes))!));
    }
}
