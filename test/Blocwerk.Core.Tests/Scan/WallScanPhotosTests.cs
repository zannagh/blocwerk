// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Capture.Scan;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>The photos of a package are asked for, hash-checked, needed before the commit and kept with their panels.</summary>
public class WallScanPhotosTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task Photos_AreMissingUntilSent_AndKeptWithTheirPanels()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        var (manifest, files) = ScanPhotoPackage.Build(h.WallId);

        var begun = await s.Service.BeginAsync(h.WallId, manifest, None);
        Assert.Contains(ScanPhotoPackage.Placed, begun.Missing);
        Assert.Contains(ScanPhotoPackage.Unplaced, begun.Missing);
        await s.PutMissingAsync(begun, files);
        Assert.Equal(ScanUploadState.Received, (await s.Service.CommitAsync(h.WallId, begun.ScanId, None)).Status);

        Assert.Equal(files[ScanPhotoPackage.Placed], await File.ReadAllBytesAsync(s.Storage.FilePath(begun.ScanId, ScanPhotoPackage.Placed)));
        await using var db = h.CreateContext();
        var stored = await db.WallScans.IgnoreQueryFilters().Where(x => x.CaptureId == begun.ScanId).Select(x => x.ManifestJson).SingleAsync();
        Assert.Equal(manifest.PanelPhotos, JsonSerializer.Deserialize<ScanManifest>(stored, CapturePackageFiles.Json)!.PanelPhotos);
    }

    [Fact]
    public async Task APhotoWithTheWrongHash_IsRefused_AndStaysMissing()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        var (manifest, files) = ScanPhotoPackage.Build(h.WallId);
        var begun = await s.Service.BeginAsync(h.WallId, manifest, None);
        var changed = files[ScanPhotoPackage.Unplaced].ToArray();
        changed[^1] ^= 1;

        var wrong = await Assert.ThrowsAsync<ScanUploadException>(() => s.PutAsync(begun.ScanId, ScanPhotoPackage.Unplaced, changed));

        Assert.Equal(ScanUploadException.Unprocessable, wrong.StatusCode);
        Assert.Contains(ScanPhotoPackage.Unplaced, (await s.Service.GetAsync(h.WallId, begun.ScanId, None)).Missing);
    }
}
