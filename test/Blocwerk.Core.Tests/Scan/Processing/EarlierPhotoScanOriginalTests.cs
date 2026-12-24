// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.EarlierPhotos;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>
/// A removed wall photo that came with a scan: exactly its upload and the scan's kept result go, or, when the scan's records
/// do not name the upload, neither, and the answer says so.
/// </summary>
public class EarlierPhotoScanOriginalTests
{
    private const string Other = "photos/IMG_B.heic";
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task ItsUploadAndTheKeptResultGo_AndNothingElseOfTheScan()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        var panel = await AppliedAsync(h, s);
        var result = s.Files.ResolvePhysicalPath((await s.JobAsync()).ResultPath!)!;
        Assert.True(File.Exists(result));
        var before = Everything(s);

        var removal = await RemoveAsync(h, s, panel);

        Assert.False(removal.ScanOriginalStays);
        Assert.Equal(new[] { Upload(s, ScanImportScenario.Photo), result }.Order(), before.Except(Everything(s)).Order());
        Assert.Null((await s.JobAsync()).ResultPath);

        // The upload is not missing: nobody is asked to send it again, and the scan is not processed again.
        var scans = new WallScanService(h.DbContextFactory, h.CurrentUser, s.Files, NullLogger<WallScanService>.Instance);
        Assert.DoesNotContain(ScanImportScenario.Photo, (await scans.GetAsync(s.Wall.WallId, s.ScanId, None)).Missing);
        var refused = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.StartAsync(s.Wall.WallId, s.ScanId, null, None));
        Assert.Equal(WallScanProcessService.AppliedRefusal, refused.Message);
    }

    [Theory]
    [InlineData("no record of the update")]
    [InlineData("the panel showed another photo")]
    [InlineData("no close-up")]
    [InlineData("a job of the scan is running")]
    public async Task WhenItIsNotClear_NothingOfTheScanGoes_AndTheAnswerSaysSo(string why)
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        var panel = await AppliedAsync(h, s);
        await SpoilAsync(h, s, why);
        var before = Everything(s);

        var removal = await RemoveAsync(h, s, panel);

        Assert.True(removal.ScanOriginalStays);
        Assert.Empty(before.Except(Everything(s)));
        await using var db = h.CreateContext();
        Assert.NotNull((await db.GpuJobs.IgnoreQueryFilters().SingleAsync(j => j.Id == s.JobId)).ResultPath);
        Assert.NotNull((await db.WallPanels.SingleAsync(p => p.Id == panel)).PhotoRemovedAt);
    }

    [Fact]
    public async Task APhotoThatCameWithoutAScan_LeavesTheScansAlone()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        await AppliedAsync(h, s);
        Guid old;
        await using (var db = h.CreateContext())
        {
            var first = await db.WallPanels.Where(p => p.WallId == s.Wall.WallId).OrderBy(p => p.Generation).FirstAsync();
            first.Photo = TestImages.Noise(50, 40);
            old = first.Id;
            await db.SaveChangesAsync();
        }

        var before = Everything(s);

        Assert.False((await RemoveAsync(h, s, old)).ScanOriginalStays);

        Assert.Empty(before.Except(Everything(s)));
    }

    /// <summary>The scan's update is applied, and a newer photo is on the wall since; returns the scan's panel.</summary>
    private static async Task<Guid> AppliedAsync(WallTestHarness h, ScanImportScenario s)
    {
        await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, s.ResultZip(), None);
        foreach (var name in new[] { ScanImportScenario.Photo, Other })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Upload(s, name))!);
            await File.WriteAllBytesAsync(Upload(s, name), [1, 2, 3]);
        }

        await using var db = h.CreateContext();
        var session = await db.WallUpdateSessions.SingleAsync(x => x.WallId == s.Wall.WallId);
        session.Status = WallUpdateSessionStatus.Promoted;
        var panel = await db.WallPanels.SingleAsync(p => p.WallId == s.Wall.WallId && p.StagedPhoto != null);
        (panel.Photo, panel.PhotoContentType, panel.StagedPhoto) = (TestImages.Noise(60, 40), "image/jpeg", null);
        var wall = await db.Walls.SingleAsync(w => w.Id == s.Wall.WallId);
        var today = TestImages.Noise(80, 60);
        (wall.CurrentGeneration, wall.Photo) = (panel.Generation + 1, today);
        db.WallPanels.Add(new WallPanel { WallId = wall.Id, Generation = panel.Generation + 1, Photo = today, PhotoContentType = "image/jpeg" });
        db.WallScanZooms.RemoveRange(await db.WallScanZooms.Where(z => z.PanelId == panel.Id).ToListAsync());
        db.WallScanZooms.Add(new WallScanZoom
        {
            PanelId = panel.Id, PhotoSha256 = ContentHash.Of(panel.Photo)!, Width = 60, Height = 40, TileSize = 64, FadeFrom = 1, FadeTo = 2,
        });
        await db.WallRefreshes.ExecuteUpdateAsync(x => x.SetProperty(r => r.Status, WallRefreshStatus.Done));
        await db.SaveChangesAsync();
        return panel.Id;
    }

    private static async Task SpoilAsync(WallTestHarness h, ScanImportScenario s, string why)
    {
        await using var db = h.CreateContext();
        switch (why)
        {
            case "no record of the update":
                File.Delete(Path.Combine(new ScanStorage(s.Files).Folder(s.ScanId), "derived", "jobs", $"{s.JobId:N}.run"));
                break;
            case "the panel showed another photo":
                (await db.WallScanZooms.SingleAsync()).PhotoSha256 = ContentHash.Of([4, 5, 6])!;
                break;
            case "no close-up":
                db.WallScanZooms.Remove(await db.WallScanZooms.SingleAsync());
                break;
            default:
                var job = await s.JobAsync();
                (job.Id, job.Status, job.InstalledAt, job.ResultPath) = (Guid.NewGuid(), GpuJobStatus.Running, null, null);
                db.GpuJobs.Add(job);
                break;
        }

        await db.SaveChangesAsync();
    }

    private static Task<EarlierPhotoRemoval> RemoveAsync(WallTestHarness h, ScanImportScenario s, Guid panel) => new EarlierPhotoService(
        h.DbContextFactory,
        h.CurrentUser,
        s.Files,
        new RemovedPhotoFiles(h.RootContextFactory, Substitute.For<IImageVariantEraser>()),
        new GalleryCopies(Substitute.For<IWallImageStorage>()),
        NullLogger<EarlierPhotoService>.Instance).RemoveAsync(s.Wall.WallId, EarlierPhotoKind.Panel, panel);

    private static string Upload(ScanImportScenario s, string name) => new ScanStorage(s.Files).FilePath(s.ScanId, name);

    /// <summary>Every file of the capture store: uploads, results, job records.</summary>
    private static List<string> Everything(ScanImportScenario s) => Directory
        .EnumerateFiles(Path.GetDirectoryName(s.Files.ResolvePhysicalPath("probe.bin")!)!, "*", SearchOption.AllDirectories).ToList();
}
