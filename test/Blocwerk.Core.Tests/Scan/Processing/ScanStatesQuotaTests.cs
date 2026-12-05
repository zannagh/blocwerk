// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>Scans on their way to an update count against the wall's waiting scans; imported and failed ones do not.</summary>
public class ScanStatesQuotaTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Theory]
    [InlineData(WallCaptureStatus.ProcessingQueued, true)]
    [InlineData(WallCaptureStatus.Processing, true)]
    [InlineData(WallCaptureStatus.Importing, true)]
    [InlineData(WallCaptureStatus.Imported, false)]
    [InlineData(WallCaptureStatus.ProcessingFailed, false)]
    public async Task AScanInAProcessingState_CountsAsWaiting_OnlyOnItsWay(WallCaptureStatus status, bool counts)
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h);
        var scanId = await p.ReceivePhotoScanAsync();
        await p.SetStatusAsync(scanId, status);
        using var s = new ScanScenario(h, options: new ScanUploadOptions { MaxWaitingScansPerWall = 1 });

        var begin = () => s.Service.BeginAsync(h.WallId, ScanPackageBuilder.Build(h.WallId).Manifest, None);

        if (counts)
        {
            Assert.Equal(ScanUploadException.Conflict, (await Assert.ThrowsAsync<ScanUploadException>(begin)).StatusCode);
        }
        else
        {
            Assert.Equal(ScanUploadState.Uploading, (await begin()).Status);
        }

        Assert.Equal(ScanUploadState.Received, (await p.Scans.Service.GetAsync(h.WallId, scanId, None)).Status);
        Assert.Equal(status, (await p.Scans.Service.ListAsync(h.WallId, None)).Single(x => x.ScanId == scanId).Status);
    }

    [Theory]
    [InlineData(WallCaptureStatus.ProcessingQueued, false)]
    [InlineData(WallCaptureStatus.Importing, false)]
    [InlineData(WallCaptureStatus.Imported, true)]
    [InlineData(WallCaptureStatus.ProcessingFailed, true)]
    public async Task ASiteAdmin_RemovesAScan_OnlyWhenNothingWorksOnIt(WallCaptureStatus status, bool removed)
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h);
        var scanId = await p.ReceivePhotoScanAsync();
        await p.SetStatusAsync(scanId, status);
        await p.Scans.ActAsSiteAdminAsync();

        var delete = () => p.Scans.Service.DeleteAsync(h.WallId, scanId, None);

        if (removed)
        {
            Assert.True(await delete());
        }
        else
        {
            var refused = await Assert.ThrowsAsync<ScanUploadException>(delete);
            Assert.Equal("This scan is being processed; wait until that is over.", refused.Message);
        }
    }
}
