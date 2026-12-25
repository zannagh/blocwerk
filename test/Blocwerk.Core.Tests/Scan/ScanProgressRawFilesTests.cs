// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Capture.Scan.Progress;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Runners;
using Blocwerk.Core.Tests.Scan.Processing;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>A scan whose raw files the retention removed has a button only where a start would still be taken.</summary>
public sealed class ScanProgressRawFilesTests
{
    [Theory]
    [InlineData(WallCaptureStatus.Received, null, ScanProgressStep.Received)]
    [InlineData(WallCaptureStatus.ProcessingFailed, "it broke. " + RunnerFailureWords.Retry, ScanProgressStep.Failed)]
    [InlineData(WallCaptureStatus.ProcessingFailed, WallScanProcessService.StartedAgainReason, ScanProgressStep.StartedAgain)]
    [InlineData(WallCaptureStatus.ProcessingFailed, WallScanProcessService.DiscardedReason, ScanProgressStep.ModelDropped)]
    public async Task WithoutRawFilesAndKeptResult_AnotherScanIsNeeded(WallCaptureStatus status, string? error, ScanProgressStep step)
    {
        using var h = new WallTestHarness();
        var s = await ScanProgressScenario.SeedAsync(h, status, error: error);
        using var scans = new ScanScenario(h);
        s.Files = scans.Files;

        var before = (await s.ReadAsync())!;
        ScanRawFiles.Delete(scans.Storage, s.ScanId, DateTimeOffset.UtcNow);
        var after = (await s.ReadAsync())!;

        Assert.Equal((step, true, false), (before.Step, before.CanStart, before.ScanAgain));
        Assert.Equal((step, false, true), (after.Step, after.CanStart, after.ScanAgain));
        Assert.Equal(WallScanProcessService.RawGoneRefusal, after.Reason);
    }

    [Fact]
    public async Task AReasonThatAlreadyAsksForAnotherScan_Stays()
    {
        using var h = new WallTestHarness();
        var s = await ScanProgressScenario.SeedAsync(h, WallCaptureStatus.ProcessingFailed, error: RunnerFailureWords.NoClearWall);
        using var scans = new ScanScenario(h);
        s.Files = scans.Files;
        ScanRawFiles.Delete(scans.Storage, s.ScanId, DateTimeOffset.UtcNow);

        var line = (await s.ReadAsync())!;

        Assert.Equal((true, RunnerFailureWords.NoClearWall), (line.ScanAgain, line.Reason));
    }

    [Fact]
    public async Task ForAViewerWhoMayNotStart_NoFileIsRead()
    {
        using var h = new WallTestHarness();
        var s = await ScanProgressScenario.SeedAsync(h, WallCaptureStatus.ProcessingFailed, error: "it broke");
        s.Files = Substitute.For<ICaptureFileStore>();
        await s.ActAsAsync(WallRole.Member);

        Assert.NotNull(await s.ReadAsync());

        Assert.Empty(s.Files.ReceivedCalls());
    }

    [Fact]
    public async Task AFailedUpdate_KeepsItsButton_WhileTheResultIsKept()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        var line = new ScanLineScenario(h, s);
        await line.FailAsync(await line.ImportAsync());
        ScanRawFiles.Delete(new ScanStorage(s.Files), s.ScanId, DateTimeOffset.UtcNow);

        var kept = (await line.ReadAsync())!;
        await using (var db = h.CreateContext())
        {
            await db.GpuJobs.IgnoreQueryFilters().Where(j => j.Id == s.JobId)
                .ExecuteUpdateAsync(x => x.SetProperty(j => j.ResultPath, (string?)null));
        }

        var gone = (await line.ReadAsync())!;

        Assert.Equal((ScanProgressStep.UpdateFailed, true, false), (kept.Step, kept.CanStart, kept.ScanAgain));
        Assert.Equal((ScanProgressStep.UpdateFailed, false, true), (gone.Step, gone.CanStart, gone.ScanAgain));
    }

    [Fact]
    public async Task AFailedImport_KeepsItsRetry_WhileTheResultFitsTheWallsModel()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        await s.Service.UploadResultAsync(
            s.Wall.WallId, s.ScanId, s.ResultZip(z => z.Files["viewer/viewer.json"] = "{ not json"u8.ToArray()), CancellationToken.None);
        ScanRawFiles.Delete(new ScanStorage(s.Files), s.ScanId, DateTimeOffset.UtcNow);
        var line = new ScanLineScenario(h, s);

        var kept = (await line.ReadAsync())!;
        await using (var db = h.CreateContext())
        {
            await db.WallGeometryModels.IgnoreQueryFilters().Where(m => m.WallId == s.Wall.WallId)
                .ExecuteUpdateAsync(x => x.SetProperty(m => m.Json, "{\"segments\":[],\"markers\":[{},{}]}"));
        }

        var changed = (await line.ReadAsync())!;

        Assert.Equal((ScanProgressStep.Failed, true, false), (kept.Step, kept.CanStart, kept.ScanAgain));
        Assert.Equal((false, true), (changed.CanStart, changed.ScanAgain));
    }
}
