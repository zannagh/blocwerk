// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Refresh;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>The first model is confirmed and the result is lost before the wall got its photos and holds.</summary>
public sealed class ScanLostFirstResultTests
{
    [Fact]
    public async Task Retry_MakesTheFirstModelAgain_AndTheWallIsMade()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        await s.ProposeAsync();
        var lost = await s.Scan.JobAsync();
        File.Delete(s.Scan.Files.ResolvePhysicalPath(lost.ResultPath!)!);
        Assert.Equal(WallCaptureStatus.ProcessingFailed, (await s.ConfirmAsync()).Status);

        await s.Scan.Service.StartAsync(s.WallId, s.Scan.ScanId, null, CancellationToken.None);
        var again = ScanResultZip.Pipeline(new ScanJobFiles(s.Scan.Files).Read(await s.Scan.JobAsync()));
        var zip = again.Write(Path.Combine(Path.GetDirectoryName(s.Scan.Files.ResolvePhysicalPath(lost.BundlePath)!)!, "second.zip"));
        await s.Scan.Service.UploadResultAsync(s.WallId, s.Scan.ScanId, File.OpenRead(zip), CancellationToken.None);

        Assert.True(new ScanJobFiles(s.Scan.Files).Read(await s.Scan.JobAsync()).IsCreate);
        Assert.Equal(WallCaptureStatus.ModelProposed, (await s.Scan.CaptureAsync()).Status);
        await s.ConfirmAsync();
        var run = await s.WorkAsync((await s.RunAsync()).Id);
        Assert.True(run.Status == WallRefreshStatus.Done, run.Error);
        Assert.Equal((22, 1), ((await s.LiveHoldsAsync()).Count, (await s.WallAsync()).CurrentGeneration));
    }
}
