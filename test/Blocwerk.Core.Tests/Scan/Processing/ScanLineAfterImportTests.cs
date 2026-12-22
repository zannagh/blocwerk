// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Capture.Scan.Progress;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>
/// The wall page's line after the import, through the real update worker: whatever ends the update without putting the
/// scan on the wall, the line stays, says so, and offers the way on.
/// </summary>
public sealed class ScanLineAfterImportTests
{
    [Fact]
    public async Task WhileTheUpdateIsMade_TheLineSaysSo_ThenItWaitsForItsCheck()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        var line = new ScanLineScenario(h, s);
        var run = await line.ImportAsync();
        var working = await line.ReadAsync();
        await line.PrepareAsync(run);
        var ready = await line.ReadAsync();

        Assert.Equal((ScanProgressStep.Importing, false), (working!.Step, working.CanStart));
        Assert.Equal((ScanProgressStep.ReviewWaits, false), (ready!.Step, ready.CanStart));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnUpdateThatReallyFails_StaysOnTheLine_WithItsReasonAndAWayOnForTheAdmin(bool emptyWall)
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        var line = new ScanLineScenario(h, s);
        await line.FailAsync(await line.ImportAsync());
        if (emptyWall)
        {
            await line.EmptyTheWallAsync();
        }

        var admin = await line.ReadAsync();
        await line.ActAsMemberAsync();
        var member = await line.ReadAsync();

        Assert.Equal((s.ScanId, ScanProgressStep.UpdateFailed, emptyWall, true), (admin!.ScanId, admin.Step, admin.FirstContent, admin.CanStart));
        Assert.Contains("could not be saved", admin.Reason);
        Assert.Equal(emptyWall ? new ScanProgress(s.ScanId, ScanProgressStep.UpdateFailed, true) : null, member);
    }

    [Fact]
    public async Task AnUpdateNobodyCheckedForADay_StaysOnTheLineOfAnEmptyWall()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        var line = new ScanLineScenario(h, s);
        await line.PrepareAsync(await line.ImportAsync());
        await line.LeaveForADayAsync();
        Assert.Null(await line.ReadAsync()); // A wall with content keeps it: nothing is missing there.
        await line.EmptyTheWallAsync();

        var admin = await line.ReadAsync();
        await line.ActAsMemberAsync();

        Assert.Equal(new ScanProgress(s.ScanId, ScanProgressStep.NotChecked, true, CanStart: true), admin);
        Assert.Equal(new ScanProgress(s.ScanId, ScanProgressStep.NotChecked, true), await line.ReadAsync());
    }

    [Fact]
    public async Task AnUpdateDiscardedStepByStep_StaysOnTheLine_AndTheScanCanBeProcessedAgain()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        var line = new ScanLineScenario(h, s);
        var run = await line.ImportAsync();
        await line.PrepareAsync(run);
        await line.DiscardStepByStepAsync(run);

        Assert.Null((await s.Service.GetInfoAsync(s.Wall.WallId, s.ScanId, CancellationToken.None)).Blocked);
        await line.EmptyTheWallAsync();
        Assert.Equal(new ScanProgress(s.ScanId, ScanProgressStep.UpdateDiscarded, true, CanStart: true), await line.ReadAsync());
    }

    /// <summary>The run then ends as discarded after a day, or as failed when it was still working; the scan is live all the same.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AScanAppliedStepByStep_HasNoLine_AndIsNotProcessedAgain_WhateverItsRunSays(bool leftForADay)
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        var line = new ScanLineScenario(h, s);
        var run = await line.ImportAsync();
        if (leftForADay)
        {
            await line.PrepareAsync(run);
            await line.ApplyStepByStepAsync(prepared: true);
            Assert.Null(await line.ReadAsync());
            await line.LeaveForADayAsync();
        }
        else
        {
            await line.ApplyStepByStepAsync(prepared: false);
            await line.FailLateAsync(run);
        }

        var refused = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.StartAsync(s.Wall.WallId, s.ScanId, null, CancellationToken.None));

        Assert.Equal(WallScanProcessService.AppliedRefusal, refused.Message);
        Assert.Null(await line.ReadAsync());
    }
}
