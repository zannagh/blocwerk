// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>A start writes the job and the scan's state together, one scan of a wall at a time, within the wall's waiting scans.</summary>
public class ScanProcessStartGuardTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task AStartThatFailsBeforeItsSave_LeavesNoJobNoBundle_AndTheScanReceived()
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h);
        var scanId = await p.ReceivePhotoScanAsync();
        p.Service.BeforeSave = () => throw new IOException("the server went down");

        await Assert.ThrowsAsync<IOException>(() => p.Service.StartAsync(h.WallId, scanId, null, None));

        await using (var db = h.CreateContext())
        {
            Assert.False(await db.GpuJobs.IgnoreQueryFilters().AnyAsync());
        }

        Assert.Equal(WallCaptureStatus.Received, (await p.CaptureAsync(scanId)).Status);
        Assert.Empty(p.StoredZips());
        p.Service.BeforeSave = null;
        var jobId = await p.Service.StartAsync(h.WallId, scanId, null, None);
        Assert.Equal((GpuJobStatus.Queued, WallCaptureStatus.ProcessingQueued), ((await p.JobAsync(jobId)).Status, (await p.CaptureAsync(scanId)).Status));
    }

    [Fact]
    public async Task ASecondScanOfTheWall_WaitsUntilTheFirstIsNoLongerOnItsWay()
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h);
        var first = await p.ReceivePhotoScanAsync();
        var second = await p.ReceivePhotoScanAsync(seed: false);
        await p.Service.StartAsync(h.WallId, first, null, None);

        var refused = await Assert.ThrowsAsync<ScanUploadException>(() => p.Service.StartAsync(h.WallId, second, null, None));
        await p.SetStatusAsync(first, WallCaptureStatus.ProcessingFailed);

        Assert.Equal("Another scan of this wall is being processed. Wait until its update is open.", refused.Message);
        Assert.NotEqual(Guid.Empty, await p.Service.StartAsync(h.WallId, second, null, None));
    }

    [Fact]
    public async Task RetryingAFailedScan_IsRefused_WhenTheWallIsFullOfWaitingScans()
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h, uploads: new ScanUploadOptions { MaxWaitingScansPerWall = 1 });
        var failed = await p.ReceivePhotoScanAsync();
        await p.SetStatusAsync(failed, WallCaptureStatus.ProcessingFailed);
        var waiting = await p.ReceivePhotoScanAsync(seed: false);

        var refused = await Assert.ThrowsAsync<ScanUploadException>(() => p.Service.StartAsync(h.WallId, failed, null, None));
        await p.Scans.ActAsSiteAdminAsync();
        await p.Scans.Service.DeleteAsync(h.WallId, waiting, None);

        Assert.Equal("This wall already has 1 scans waiting; process or remove one of them first.", refused.Message);
        Assert.NotEqual(Guid.Empty, await p.Service.StartAsync(h.WallId, failed, null, None));
    }

    [Fact]
    public async Task RemovingAFailedScan_DeletesItsJobsBundle()
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h);
        var scanId = await p.ReceivePhotoScanAsync();
        await p.Service.StartAsync(h.WallId, scanId, null, None);
        await p.SetStatusAsync(scanId, WallCaptureStatus.ProcessingFailed);
        Assert.Single(p.StoredZips());
        await p.Scans.ActAsSiteAdminAsync();

        await p.Scans.Service.DeleteAsync(h.WallId, scanId, None);

        Assert.Empty(p.StoredZips());
    }
}
