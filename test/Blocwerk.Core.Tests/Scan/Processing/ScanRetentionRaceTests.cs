// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Retention;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Entities;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>Processing starts while retention is about to delete the scan: the scan is looked at again under its lock.</summary>
public class ScanRetentionRaceTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task AScanWhoseProcessingStartsMeanwhile_IsNotDeleted()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h, start: false);
        var storage = new ScanStorage(s.Files);
        Directory.CreateDirectory(Path.Combine(storage.Folder(s.ScanId), "photos"));
        await File.WriteAllBytesAsync(storage.FilePath(s.ScanId, ScanImportScenario.Photo), [1, 2, 3]);
        var clock = new MutableTestClock(DateTimeOffset.UtcNow + TimeSpan.FromDays(20));
        var retention = new ScanRetention(
            h.RootContextFactory, s.Files, new ScanRetentionOptions { DryRun = false }, NullLogger<ScanRetention>.Instance, clock: clock);
        await retention.RunAsync(None);
        clock.Advance(TimeSpan.FromDays(4));

        var holding = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        s.Service.BeforeSave = async () =>
        {
            holding.SetResult();
            await release.Task;
        };
        var start = s.Service.StartAsync(s.Wall.WallId, s.ScanId, null, None);
        await holding.Task;

        // Planned while the scan still says Received; the delete then waits for the lock the start holds.
        var planned = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        retention.RawSize = (st, id) =>
        {
            planned.TrySetResult();
            return ScanRawFiles.Size(st, id);
        };
        var sweep = Task.Run(() => retention.RunAsync(None));
        await planned.Task;
        release.SetResult();
        await start;

        Assert.Equal(0, (await sweep).Count);
        Assert.True(File.Exists(storage.FilePath(s.ScanId, ScanImportScenario.Photo)));
        Assert.Equal(WallCaptureStatus.ProcessingQueued, (await s.CaptureAsync()).Status);
    }
}
