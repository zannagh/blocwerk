// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.LookOver;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Refresh;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>A new wall's first scan goes live without an Apply, once, and only while the wall is empty and nobody chose anything.</summary>
public sealed class FirstScanGoesLiveTests
{
    [Fact]
    public async Task ItIsLiveWithoutAnApply_AndTheWallSaysThatNobodyCheckedItsHolds_UntilSomebodyDid()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);

        var run = await s.WorkAsync(await s.ImportAsync());

        Assert.True(run.Status == WallRefreshStatus.Done, run.Error);
        Assert.Equal((WallRefreshProcessor.AppliedByItselfDetail, RefreshStepState.Skipped), Review(run));
        Assert.Equal(ScanResultImporter.FirstImportedStage, (await s.Scan.CaptureAsync()).Stage);
        await s.Scan.Push.Received(1).NotifyFirstScanLiveAsync(s.WallId, h.Owner.Id);
        await s.Scan.Push.DidNotReceiveWithAnyArgs().NotifyWallUpdateReadyAsync(default);

        var lookOver = LookOver(h);
        var state = await lookOver.GetStateAsync(s.WallId);
        Assert.Equal((true, 0, (int?)22), (state!.Pending, state.OpenFindings, state.UncheckedHolds));
        Assert.Null(state.UncheckedModel); // A person confirmed it.
        await lookOver.FinishAsync(s.WallId, leaveOpen: false);
        state = await lookOver.GetStateAsync(s.WallId);
        Assert.Equal((false, (int?)null), (state!.Pending, state.UncheckedHolds));
    }

    [Fact]
    public async Task ANoticeThatCannotBeMade_LeavesTheRunDone()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        var id = await s.ImportAsync();
        var factory = new FailsOnceWhenDoneFactory(h.RootContextFactory, id);

        await s.WorkerOver(factory).ProcessAsync(id, CancellationToken.None);

        var run = await s.RunAsync();
        Assert.True(factory.Failed, "no read failed after the run was done");
        Assert.True(run.Status == WallRefreshStatus.Done, run.Error);
        Assert.Equal((22, 1), ((await s.LiveHoldsAsync()).Count, (await s.WallAsync()).CurrentGeneration));
    }

    /// <summary>"Empty this wall and start again" is for exactly this wall: nobody looked at the scan before it went live.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AWallThatWentLiveByItself_CanStartAgain_BeforeAndAfterItsHoldsWereChecked(bool isChecked)
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        await s.WorkAsync(await s.ImportAsync());
        if (isChecked)
        {
            await LookOver(h).FinishAsync(s.WallId, leaveOpen: false);
        }

        Assert.Null((await s.Scan.Service.GetStartAgainAsync(s.WallId, CancellationToken.None))!.Stopped);
        await s.Scan.Service.StartAgainAsync(s.WallId, s.Scan.ScanId, CancellationToken.None);

        await ScanStartAgainTests.AssertEmptyAsync(h, s);
        var state = await LookOver(h).GetStateAsync(s.WallId);
        Assert.False(state is { Pending: true } or { UncheckedHolds: not null });
    }

    [Theory]
    [InlineData("hold")]
    [InlineData("photo")]
    [InlineData("boulder")]
    public async Task WhatIsAddedBetweenTheCheckAndThePromote_IsKept_AndAPersonApplies(string what)
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        var id = await s.ImportAsync();

        // The third match is the one Apply makes, after the wall was found empty.
        var resumes = 0;
        s.Scan.Actors.Actors = s.Scan.Actors.Actors with
        {
            BigUpdate = new HookedBigUpdate(s.Scan.Actors.Actors.BigUpdate, () => ++resumes == 3 ? AddAsync(h, s.WallId, what) : Task.CompletedTask),
        };

        var run = await s.WorkAsync(id);

        Assert.Equal(3, resumes);
        Assert.Equal(WallRefreshStatus.ReadyToApply, run.Status);
        Assert.False(RefreshTimeline.Summary(run)!.AppliedByItself);
        var wall = await s.WallAsync();
        Assert.Equal((0, null), (wall.CurrentGeneration, wall.LookOverPendingSince));
        if (what == "photo")
        {
            Assert.Equal(new byte[] { 7 }, wall.Photo);
            Assert.Equal(new WallNoLongerEmptyException().Message, run.Error);
        }

        await AssertReviewNoticeOnceAsync(s);
    }

    [Fact]
    public async Task AWallThatGotAPhotoBeforeTheRun_WaitsInTheReview()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        var id = await s.ImportAsync();
        await AddAsync(h, s.WallId, "photo");

        var run = await s.WorkAsync(id);

        Assert.Equal(WallRefreshStatus.ReadyToApply, run.Status);
        Assert.Null(run.Error);
        await AssertReviewNoticeOnceAsync(s);
    }

    /// <summary>Before the run wrote its own decisions, between the two summaries, and while it is already applying.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task AChoiceMadeWhileItIsWorkedOut_LeavesTheApplyToAPerson(int atResume)
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        var id = await s.ImportAsync();
        var actors = s.Scan.Actors.Actors;
        var resumes = 0;
        s.Scan.Actors.Actors = actors with
        {
            BigUpdate = new HookedBigUpdate(actors.BigUpdate, async () =>
            {
                if (++resumes == atResume)
                {
                    await using var db = h.CreateContext();
                    var hold = await db.Holds.FirstAsync(x => x.WallId == s.WallId && x.Generation == 1);
                    await actors.Sessions.SaveNewCentreHoldDecisionAsync(s.WallId, hold.Id, discarded: true);
                }
            }),
        };

        var run = await s.WorkAsync(id);

        Assert.Equal(WallRefreshStatus.ReadyToApply, run.Status);
        Assert.Equal(0, (await s.WallAsync()).CurrentGeneration);
        await AssertReviewNoticeOnceAsync(s);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task AFailureOnTheWay_EndsInTheReview_IsNotTriedAgain_AndAPersonCanApply(int failingResume)
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        var id = await s.ImportAsync();
        var actors = s.Scan.Actors.Actors;
        var resumes = 0;
        s.Scan.Actors.Actors = actors with
        {
            BigUpdate = new HookedBigUpdate(actors.BigUpdate, () => ++resumes == failingResume ? throw new InvalidOperationException("no matcher") : Task.CompletedTask),
        };

        var run = await s.WorkAsync(id);
        Assert.Equal(WallRefreshStatus.ReadyToApply, run.Status);
        await AssertReviewNoticeOnceAsync(s);

        // The worker looks at the run again, as it does after every answer in the review: it stays there.
        run = await s.WorkAsync(id);
        Assert.Equal(WallRefreshStatus.ReadyToApply, run.Status);

        await s.ApplyAsync(id);
        Assert.Equal(("Confirmed", RefreshStepState.Done), Review(await s.RunAsync()));
        Assert.Equal(22, (await s.LiveHoldsAsync()).Count);
        Assert.Null((await LookOver(h).GetStateAsync(s.WallId))!.UncheckedHolds);
        await AssertReviewNoticeOnceAsync(s);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARestartWhileApplying_BeforeOrAfterThePromote_IsLiveOnce_WithOneNotice(bool promoted)
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        var id = await s.ImportAsync();
        using var stop = new CancellationTokenSource();
        var actors = s.Scan.Actors.Actors;
        s.Scan.Actors.Actors = actors with { BigUpdate = new StoppingBigUpdate(actors.BigUpdate, stop, promoted) };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => s.Processor.ProcessAsync(id, stop.Token));
        Assert.Equal((WallRefreshStatus.Applying, promoted ? 1 : 0), ((await s.RunAsync()).Status, (await s.WallAsync()).CurrentGeneration));
        s.Scan.Actors.Actors = actors;

        var run = await s.WorkAsync(id);

        Assert.True(run.Status == WallRefreshStatus.Done, run.Error);
        Assert.Equal((WallRefreshProcessor.AppliedByItselfDetail, RefreshStepState.Skipped), Review(run));
        Assert.Equal((22, 1), ((await s.LiveHoldsAsync()).Count, (await s.WallAsync()).CurrentGeneration));
        await s.Scan.Push.Received(1).NotifyFirstScanLiveAsync(s.WallId, h.Owner.Id);
        await s.Scan.Push.DidNotReceiveWithAnyArgs().NotifyWallUpdateReadyAsync(default);
    }

    [Fact]
    public async Task ANewWallsFirstPhotosWithoutAScan_WaitInTheReview()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        var id = await s.ImportAsync();
        await using (var db = h.CreateContext())
        {
            (await db.WallUpdateSessions.SingleAsync(x => x.WallId == s.WallId)).ScanModelId = null;
            await db.SaveChangesAsync();
        }

        Assert.Equal(WallRefreshStatus.ReadyToApply, (await s.WorkAsync(id)).Status);
        await AssertReviewNoticeOnceAsync(s);
    }

    [Fact]
    public async Task ASiteAdminWhoIsNotTheWallsAdmin_StartedIt_SoItWaitsInTheReview()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        var id = await s.ImportAsync();
        var actors = s.Scan.Actors.Actors;
        var big = Substitute.For<IWallBigUpdateService>();
        big.GetStagedAsync(s.WallId).Returns(_ => actors.BigUpdate.GetStagedAsync(s.WallId));
        big.ResumeAsync(s.WallId, Arg.Any<bool>()).Returns(c => actors.BigUpdate.ResumeAsync(s.WallId, c.Arg<bool>()));
        big.PreviewHoldMovesAsync(s.WallId, Arg.Any<BigUpdateConfirmation>()).Returns(c => actors.BigUpdate.PreviewHoldMovesAsync(s.WallId, c.Arg<BigUpdateConfirmation>()));
        big.PromoteAsync(default, default!, default, default).ThrowsAsyncForAnyArgs(new UnauthorizedAccessException());
        s.Scan.Actors.Actors = actors with { BigUpdate = big };

        var run = await s.WorkAsync(id);

        Assert.Equal((WallRefreshStatus.ReadyToApply, 0), (run.Status, (await s.WallAsync()).CurrentGeneration));
        await AssertReviewNoticeOnceAsync(s);
    }

    [Fact]
    public async Task AnImportThatFails_TellsWhoStartedItOnce()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        await s.ProposeAsync();
        s.Scan.Actors.During = () => throw new InvalidOperationException("stopped");

        Assert.Equal(WallCaptureStatus.ProcessingFailed, (await s.ConfirmAsync()).Status);

        await s.Scan.Push.Received(1).NotifyFirstScanFailedAsync(s.WallId, h.Owner.Id);
    }

    [Fact]
    public async Task ARunThatFailsBeforeItsReview_TellsWhoStartedItOnce()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        var id = await s.ImportAsync();
        var actors = s.Scan.Actors.Actors;
        s.Scan.Actors.Actors = actors with { Sessions = new FailingDecisionSessions(actors.Sessions) };

        Assert.Equal(WallRefreshStatus.Failed, (await s.WorkAsync(id)).Status);

        await s.Scan.Push.Received(1).NotifyFirstScanFailedAsync(s.WallId, h.Owner.Id);
        await s.Scan.Push.DidNotReceiveWithAnyArgs().NotifyWallUpdateReadyAsync(default);
    }

    internal static WallLookOverService LookOver(WallTestHarness h) =>
        new(
            h.DbContextFactory, h.CurrentUser, Substitute.For<IWallService>(), Substitute.For<IHoldDuplicateService>(), Substitute.For<ICaptureFileStore>(),
            NullLogger<WallLookOverService>.Instance);

    private static (string? Detail, RefreshStepState State) Review(WallRefresh run)
    {
        var step = RefreshTimeline.Steps(run).Single(x => x.Key == RefreshTimeline.Review);
        return (step.Detail, step.State);
    }

    private static async Task AssertReviewNoticeOnceAsync(FirstScanScenario s)
    {
        Assert.Single(s.Scan.Push.ReceivedCalls(), c => c.GetMethodInfo().Name == nameof(IPushNotificationService.NotifyWallUpdateReadyAsync));
        await s.Scan.Push.DidNotReceiveWithAnyArgs().NotifyFirstScanLiveAsync(default, default);
    }

    private static async Task AddAsync(WallTestHarness h, Guid wallId, string what)
    {
        await using var db = h.CreateContext();
        switch (what)
        {
            case "hold":
                db.Holds.Add(new Hold { WallId = wallId, X = 0.5, Y = 0.5, Radius = 0.01, Generation = 0 });
                break;
            case "photo":
                (await db.Walls.FirstAsync(w => w.Id == wallId)).Photo = [7];
                break;
            default:
                db.Boulders.Add(new Boulder { WallId = wallId, Name = "First", CreatedByUserId = h.Owner.Id });
                break;
        }

        await db.SaveChangesAsync();
    }
}
