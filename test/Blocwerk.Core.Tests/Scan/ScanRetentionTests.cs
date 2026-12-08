// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Retention;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>An unprocessed scan goes after 14 days, never without a warning first; a dry run only lists it.</summary>
public class ScanRetentionTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task AnUnprocessedScan_IsWarnedAbout_ThenRemoved()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        var scanId = (await s.ReceiveAsync()).ScanId!.Value;
        var clock = new MutableTestClock(DateTimeOffset.UtcNow);
        var retention = Retention(h, s, clock, dryRun: false);

        clock.Advance(TimeSpan.FromDays(10));
        await retention.RunAsync(None);
        Assert.Null(ScanRawFiles.WarnedAt(s.Storage, scanId));

        clock.Advance(TimeSpan.FromDays(1.1));
        await retention.RunAsync(None);
        Assert.NotNull(ScanRawFiles.WarnedAt(s.Storage, scanId));

        clock.Advance(TimeSpan.FromDays(2));
        Assert.Equal(0, (await retention.RunAsync(None)).Count);

        clock.Advance(TimeSpan.FromDays(1.1));
        Assert.Equal(1, (await retention.RunAsync(None)).Count);
        Assert.False(Directory.Exists(s.Storage.Folder(scanId)));
        await using var db = h.CreateContext();
        Assert.False(await db.WallCaptures.IgnoreQueryFilters().AnyAsync(c => c.Id == scanId));
    }

    [Fact]
    public async Task AnOverdueScanNobodyWasWarnedAbout_GetsTheWholeNoticeFirst()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        var scanId = (await s.ReceiveAsync()).ScanId!.Value;
        var clock = new MutableTestClock(DateTimeOffset.UtcNow + TimeSpan.FromDays(90));
        var retention = Retention(h, s, clock, dryRun: false);

        await retention.RunAsync(None);

        Assert.True(Directory.Exists(s.Storage.Folder(scanId)));
        var item = Assert.Single(await retention.PlanAsync(None));
        Assert.Equal(clock.GetUtcNow() + TimeSpan.FromDays(3), item.DeletesAt);
    }

    [Fact]
    public async Task ADryRun_ListsAndReports_ButNeitherWarnsNorDeletes()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        var scanId = (await s.ReceiveAsync()).ScanId!.Value;
        var clock = new MutableTestClock(DateTimeOffset.UtcNow + TimeSpan.FromDays(90));

        var outcome = await Retention(h, s, clock, dryRun: true).RunAsync(None);

        Assert.Equal(1, outcome.Count);
        Assert.True(outcome.Bytes > 0);
        Assert.Null(ScanRawFiles.WarnedAt(s.Storage, scanId));
        Assert.True(ScanRawFiles.Size(s.Storage, scanId) > 0);
    }

    [Fact]
    public async Task AnUnprocessedScanWithAPointCloud_LosesItsRawFilesOnly()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        var scanId = (await s.ReceiveAsync()).ScanId!.Value;
        var cloud = s.Storage.FilePath(scanId, ScanStorage.PointCloudFile);
        Directory.CreateDirectory(Path.GetDirectoryName(cloud)!);
        await File.WriteAllBytesAsync(cloud, [1, 2, 3]);
        await using (var db = h.CreateContext())
        {
            (await db.WallScans.IgnoreQueryFilters().FirstAsync(x => x.CaptureId == scanId)).PointCloudPath = ScanStorage.PointCloudFile;
            await db.SaveChangesAsync();
        }

        var clock = new MutableTestClock(DateTimeOffset.UtcNow + TimeSpan.FromDays(90));
        var retention = Retention(h, s, clock, dryRun: false);
        await retention.RunAsync(None);
        clock.Advance(TimeSpan.FromDays(4));
        await retention.RunAsync(None);

        Assert.True(File.Exists(cloud));
        Assert.Equal(0, ScanRawFiles.Size(s.Storage, scanId));
        Assert.Empty((await s.Service.GetAsync(h.WallId, scanId, None)).Missing);
        Assert.Empty(await retention.PlanAsync(None));
        Assert.Equal(WallCaptureStatus.Received, (await StatusAsync(h, scanId)));
    }

    [Fact]
    public async Task TheWarning_GoesToTheWallsOwnerAndAdmins_AndTheListShowsTheDateOnceDeletingIsOn()
    {
        using var h = new WallTestHarness();
        using var s = new ScanScenario(h);
        await s.SeedScanWallAsync();
        await s.ReceiveAsync();
        var on = new WallScanService(
            h.DbContextFactory, h.CurrentUser, s.Files, NullLogger<WallScanService>.Instance,
            retention: Retention(h, s, TimeProvider.System, dryRun: false));

        Assert.NotNull(Assert.Single(await on.ListAsync(h.WallId, None)).DeletesAt);
        Assert.Null(Assert.Single(await s.Service.ListAsync(h.WallId, None)).DeletesAt);
        await using var db = h.CreateContext();
        Assert.Equal([h.Owner.Id], await PushNotificationService.WallAdminIdsAsync(db, h.WallId));
    }

    private static ScanRetention Retention(WallTestHarness h, ScanScenario s, TimeProvider clock, bool dryRun) =>
        new(h.RootContextFactory, s.Files, new ScanRetentionOptions { DryRun = dryRun }, NullLogger<ScanRetention>.Instance, clock: clock);

    private static async Task<WallCaptureStatus> StatusAsync(WallTestHarness h, Guid scanId)
    {
        await using var db = h.CreateContext();
        return (await db.WallCaptures.IgnoreQueryFilters().FirstAsync(c => c.Id == scanId)).Status;
    }
}
