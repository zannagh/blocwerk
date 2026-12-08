// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Retention;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>
/// A scan's raw files go 30 days after its update was applied or discarded, and nothing else does: the wall's photos,
/// tiles and meshes stay. An open update keeps them.
/// </summary>
public class ScanRetentionAfterUpdateTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Theory]
    [InlineData(WallRefreshStatus.Done)]
    [InlineData(WallRefreshStatus.Discarded)]
    public async Task RawFiles_Go30DaysAfterTheUpdateEnded_NothingElseDoes(WallRefreshStatus end)
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        var run = (await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, s.ResultZip(), None)).RefreshId!.Value;
        var storage = new ScanStorage(s.Files);
        Directory.CreateDirectory(Path.Combine(storage.Folder(s.ScanId), "photos"));
        await File.WriteAllBytesAsync(storage.FilePath(s.ScanId, ScanImportScenario.Photo), [1, 2, 3]);
        var clock = new MutableTestClock(DateTimeOffset.UtcNow);
        var retention = new ScanRetention(
            h.RootContextFactory, s.Files, new ScanRetentionOptions { DryRun = false }, NullLogger<ScanRetention>.Instance, clock: clock);

        // Still open: nothing is scheduled, however old.
        Assert.Empty(await retention.PlanAsync(None));
        await using (var db = h.CreateContext())
        {
            await db.WallRefreshes.IgnoreQueryFilters().Where(r => r.Id == run)
                .ExecuteUpdateAsync(x => x.SetProperty(r => r.Status, end).SetProperty(r => r.CompletedAt, clock.GetUtcNow()));
        }

        clock.Advance(TimeSpan.FromDays(29));
        Assert.Equal(0, (await retention.RunAsync(None)).Count);
        var kept = OutsideTheRawFiles(s, storage);

        clock.Advance(TimeSpan.FromDays(1.1));
        Assert.Equal(1, (await retention.RunAsync(None)).Count);

        Assert.False(File.Exists(storage.FilePath(s.ScanId, ScanImportScenario.Photo)));
        Assert.NotNull(ScanRawFiles.RemovedAt(storage, s.ScanId));
        Assert.Equal(WallCaptureStatus.Imported, (await s.CaptureAsync()).Status);
        Assert.NotEmpty(kept);
        Assert.All(kept, path => Assert.True(File.Exists(path), path));

        // The kept result may still be imported again; once it is gone too, there is nothing to process.
        if (end == WallRefreshStatus.Discarded)
        {
            await using (var db = h.CreateContext())
            {
                await db.GpuJobs.IgnoreQueryFilters().Where(j => j.Id == s.JobId)
                    .ExecuteUpdateAsync(x => x.SetProperty(j => j.ResultPath, (string?)null));
            }

            var refused = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.StartAsync(s.Wall.WallId, s.ScanId, null, None));
            Assert.Equal(WallScanProcessService.RawGoneRefusal, refused.Message);
        }
    }

    /// <summary>Every file of the capture store but the raw one: wall copies, job files, the scan's derived records.</summary>
    private static List<string> OutsideTheRawFiles(ScanImportScenario s, ScanStorage storage)
    {
        var root = Path.GetDirectoryName(s.Files.ResolvePhysicalPath("probe.bin")!)!;
        var raw = storage.FilePath(s.ScanId, ScanImportScenario.Photo);
        return Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Where(p => p != raw).ToList();
    }
}
