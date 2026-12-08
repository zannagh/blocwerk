// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Redetect;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

using static Blocwerk.Core.Tests.RedetectControllerKit;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>/api/v1/walls/{w}/panels/{p}/redetect</c>: re-detect for the companion app without a long request. Starting answers
/// 202 and the plan runs in the background as its starter (its own scope and cancellation); polling shows Running, Ready
/// or Failed; apply takes a ready plan with its accepted keys; discard and a newer plan cancel a running one; the server
/// runs at most two detector runs and queues a few more, one user one running and one waiting, refusing the rest with 429.
/// </summary>
public sealed class DevicePanelRedetectControllerTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(WallRole.Admin)]
    [InlineData(WallRole.Moderator)]
    public async Task TheHoldEditors_StartPollAndApply_AsThemselves_OutsideTheRequest(WallRole? role)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        if (role is { } r)
        {
            f.Harness.ActingUser = await f.Harness.AddMemberAsync($"{r}@test", r);
        }

        RedetectRun.Detects(f.Harness, new DetectedHold(0.2, 0.2, 0.02, "blue", 0.95));
        var (store, runner) = Real(f);
        var started = Value<DeviceRedetectStateResponse>(await Controller(f, store, runner).Start(f.Harness.WallId, f.PanelId, default), 202);
        Assert.Equal("Running", started.State);

        await store.Find(started.PlanId, f.Harness.ActingUser.Id, f.Harness.WallId, f.PanelId)!.Done;
        var ready = Value<DeviceRedetectStateResponse>(await Controller(f, store, runner).Get(f.Harness.WallId, f.PanelId, started.PlanId, default), 200);
        Assert.Equal("Ready", ready.State);
        var newHold = Assert.Single(ready.Plan!.Proposals, p => p.Kind == nameof(RedetectProposalKind.NewHold));

        var done = Value<PanelRedetectSummary>(await Controller(f, store, runner).Apply(
            f.Harness.WallId, f.PanelId, started.PlanId, new DeviceRedetectApplyRequest { Accepted = [newHold.Key] }, default), 200);
        Assert.Equal(1, done.NewHolds);
        Refused(await Controller(f, store, runner).Apply(f.Harness.WallId, f.PanelId, started.PlanId, None, default), 404, DevicePanelRedetectController.PlanGone);
    }

    [Fact]
    public async Task ARefusedPlan_IsFailedWithItsMessage_AndCannotBeApplied()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var planner = new ControlledRedetectPlanner();
        var (store, runner) = Fake(planner);
        var planId = Value<DeviceRedetectStateResponse>(await Controller(f, store, runner).Start(f.Harness.WallId, f.PanelId, default), 202).PlanId;
        await planner.WaitForRunsAsync();

        Refused(await Controller(f, store, runner).Apply(f.Harness.WallId, f.PanelId, planId, None, default), 409, DevicePanelRedetectController.NotReady);
        planner.Runs[0].Run.SetException(new UserFacingException("Re-detect is turned off on this server."));
        await store.Find(planId, f.Harness.Owner.Id, f.Harness.WallId, f.PanelId)!.Done;

        var failed = Value<DeviceRedetectStateResponse>(await Controller(f, store, runner).Get(f.Harness.WallId, f.PanelId, planId, default), 200);
        Assert.Equal(("Failed", "Re-detect is turned off on this server."), (failed.State, failed.Message));
        Refused(await Controller(f, store, runner).Apply(f.Harness.WallId, f.PanelId, planId, None, default), 409);
    }

    [Fact]
    public async Task DiscardingARunningPlan_CancelsItsOwnToken_NotTheRequests_AndForgetsIt()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var planner = new ControlledRedetectPlanner();
        var (store, runner) = Fake(planner);
        using var request = new CancellationTokenSource();
        var planId = Value<DeviceRedetectStateResponse>(await Controller(f, store, runner).Start(f.Harness.WallId, f.PanelId, request.Token), 202).PlanId;
        await planner.WaitForRunsAsync();
        var entry = store.Find(planId, f.Harness.Owner.Id, f.Harness.WallId, f.PanelId)!;

        request.Cancel(); // the request ending does not touch the run
        Assert.False(planner.Runs[0].Token.IsCancellationRequested);

        Assert.IsType<NoContentResult>(await Controller(f, store, runner).Discard(f.Harness.WallId, f.PanelId, planId, default));
        Assert.True(planner.Runs[0].Token.IsCancellationRequested);
        planner.Runs[0].Run.SetCanceled(planner.Runs[0].Token);
        await entry.Done;
        Assert.Equal("Failed", entry.State);
        Refused(await Controller(f, store, runner).Get(f.Harness.WallId, f.PanelId, planId, default), 404, DevicePanelRedetectController.PlanGone);
    }

    [Fact]
    public async Task StartingAgain_CancelsTheEarlierPlanForThePanel()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var planner = new ControlledRedetectPlanner();
        var (store, runner) = Fake(planner);

        var first = Value<DeviceRedetectStateResponse>(await Controller(f, store, runner).Start(f.Harness.WallId, f.PanelId, default), 202).PlanId;
        await planner.WaitForRunsAsync();
        var second = Value<DeviceRedetectStateResponse>(await Controller(f, store, runner).Start(f.Harness.WallId, f.PanelId, default), 202).PlanId;
        Assert.True(planner.Runs[0].Token.IsCancellationRequested);

        // One run per user: the newer plan starts once the cancelled detection has ended (the detector takes no token).
        planner.Runs[0].Run.SetCanceled(planner.Runs[0].Token);
        await planner.WaitForRunsAsync();

        Assert.False(planner.Runs[1].Token.IsCancellationRequested);
        Refused(await Controller(f, store, runner).Get(f.Harness.WallId, f.PanelId, first, default), 404);
        Assert.Equal("Running", Value<DeviceRedetectStateResponse>(await Controller(f, store, runner).Get(f.Harness.WallId, f.PanelId, second, default), 200).State);
    }

    /// <summary>
    /// Two detector runs at once and one waiting (in this test), each user's own: a fourth user's plan is 429, and the
    /// waiting one runs when a slot frees.
    /// </summary>
    [Fact]
    public async Task TheServer_RunsTwoAtOnce_QueuesTheNext_AndRefusesBeyondTheQueue()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var planner = new ControlledRedetectPlanner();
        var store = new RedetectPlanStore();
        var runner = new RedetectPlanRunner(store, planner, NullLogger<RedetectPlanRunner>.Instance, maxConcurrent: 2, maxQueued: 1);

        for (var i = 0; i < 3; i++)
        {
            f.Harness.ActingUser = await f.Harness.AddMemberAsync($"admin{i}@test", WallRole.Admin);
            Value<DeviceRedetectStateResponse>(await Controller(f, store, runner).Start(f.Harness.WallId, f.PanelId, default), 202);
        }

        await planner.WaitForRunsAsync(2);
        f.Harness.ActingUser = await f.Harness.AddMemberAsync("admin3@test", WallRole.Admin);
        Refused(await Controller(f, store, runner).Start(f.Harness.WallId, f.PanelId, default), 429, DevicePanelRedetectController.Busy);
        Assert.Equal(2, planner.Runs.Count); // the third waits for a slot

        planner.Runs[0].Run.SetResult(ControlledRedetectPlanner.Empty(f.Harness.WallId, f.PanelId));
        await planner.WaitForRunsAsync();
        Assert.Equal(3, planner.Runs.Count);
    }

    /// <summary>
    /// One user has one plan running and one waiting, never both detector slots: a third panel is 429 for them while
    /// another user still gets in, and starting a panel again takes over its slot instead of a new one.
    /// </summary>
    [Fact]
    public async Task OneUser_RunsOneAtATime_WaitsWithOneMore_AndARepostTakesOverItsSlot()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var (second, third) = (await AddPanelAsync(f), await AddPanelAsync(f));
        var planner = new ControlledRedetectPlanner();
        var (store, runner) = Fake(planner);

        Value<DeviceRedetectStateResponse>(await Controller(f, store, runner).Start(f.Harness.WallId, f.PanelId, default), 202);
        Value<DeviceRedetectStateResponse>(await Controller(f, store, runner).Start(f.Harness.WallId, second, default), 202);
        await planner.WaitForRunsAsync();
        Refused(await Controller(f, store, runner).Start(f.Harness.WallId, third, default), 429, DevicePanelRedetectController.Busy);
        Assert.Single(planner.Runs); // the second waits for the user's first, though a server slot is free

        var replaced = Value<DeviceRedetectStateResponse>(await Controller(f, store, runner).Start(f.Harness.WallId, second, default), 202);
        Assert.Equal("Running", replaced.State);

        f.Harness.ActingUser = await f.Harness.AddMemberAsync("admin@test", WallRole.Admin);
        Value<DeviceRedetectStateResponse>(await Controller(f, store, runner).Start(f.Harness.WallId, third, default), 202);
        await planner.WaitForRunsAsync();
        Assert.Equal(2, planner.Runs.Count);
    }

    [Fact]
    public async Task AUsersRunGate_IsDropped_OnceTheirLastPlanEnded()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var planner = new ControlledRedetectPlanner();
        var (store, runner) = Fake(planner);
        Value<DeviceRedetectStateResponse>(await Controller(f, store, runner).Start(f.Harness.WallId, f.PanelId, default), 202);
        await planner.WaitForRunsAsync();
        Assert.Equal(1, runner.GatedUsers);

        planner.Runs[0].Run.SetResult(ControlledRedetectPlanner.Empty(f.Harness.WallId, f.PanelId));
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (runner.GatedUsers > 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }

        Assert.Equal(0, runner.GatedUsers);
    }

    [Fact]
    public async Task APanelThatIsNotTheWalls_Gets404_AndNothingRuns()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var planner = new ControlledRedetectPlanner();
        var (store, runner) = Fake(planner);

        Refused(await Controller(f, store, runner).Start(f.Harness.WallId, Guid.NewGuid(), default), 404, DevicePanelRedetectController.PanelGone);
        Assert.Empty(planner.Runs);
    }

    [Theory]
    [InlineData(WallRole.Member)]
    [InlineData(WallRole.Guest)]
    public async Task AMemberWhoIsNoEditor_Gets403_AndNothingRuns(WallRole role)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        f.Harness.ActingUser = await f.Harness.AddMemberAsync($"{role}@test", role);
        var planner = new ControlledRedetectPlanner();
        var (store, runner) = Fake(planner);

        Refused(await Controller(f, store, runner).Start(f.Harness.WallId, f.PanelId, default), 403, DevicePanelRedetectController.EditorsOnly);
        Assert.Empty(planner.Runs);
    }

    [Fact]
    public async Task AnotherAccount_AnUnknownWall_AndAnotherUsersPlan_Get404()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var planner = new ControlledRedetectPlanner();
        var (store, runner) = Fake(planner);
        var planId = Value<DeviceRedetectStateResponse>(await Controller(f, store, runner).Start(f.Harness.WallId, f.PanelId, default), 202).PlanId;

        Assert.IsType<NotFoundResult>(await Controller(f, store, runner).Start(Guid.NewGuid(), f.PanelId, default));
        Refused(await Controller(f, store, runner).Get(f.Harness.WallId, Guid.NewGuid(), planId, default), 404);
        f.Harness.ActingUser = await f.Harness.AddMemberAsync("admin@test", WallRole.Admin);
        Refused(await Controller(f, store, runner).Get(f.Harness.WallId, f.PanelId, planId, default), 404);
        f.Harness.ActingUser = await OutsiderAsync(f.Harness);
        Assert.IsType<NotFoundResult>(await Controller(f, store, runner).Get(f.Harness.WallId, f.PanelId, planId, default));
    }

    [Fact]
    public void TheStore_CancelsAReplacedPlan_ForgetsExpiredOnes_AndCapsEachUserOnTheirOwn()
    {
        var clock = new VisitTestClock(DateTimeOffset.UtcNow);
        var store = new RedetectPlanStore(clock);
        var (user, wall, panel) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        var (first, firstEntry) = store.Add(user, wall, panel);
        var (second, _) = store.Add(user, wall, panel);
        Assert.True(firstEntry.Cancellation.IsCancellationRequested);
        Assert.Null(store.Find(first, user, wall, panel));
        Assert.Null(store.Find(second, Guid.NewGuid(), wall, panel));

        clock.Advance(RedetectPlanStore.Lifetime);
        Assert.Null(store.Find(second, user, wall, panel));

        var other = store.Add(Guid.NewGuid(), wall, panel).Id;
        var kept = new List<Guid>();
        for (var i = 0; i < RedetectPlanStore.MaxPlansPerUser + 5; i++)
        {
            clock.Advance(TimeSpan.FromMilliseconds(1));
            kept.Add(store.Add(user, wall, Guid.NewGuid()).Id);
        }

        Assert.Equal(RedetectPlanStore.MaxPlansPerUser, kept.Count(store.Contains));
        Assert.All(kept.Take(5), id => Assert.False(store.Contains(id))); // the user's oldest went first
        Assert.True(store.Contains(other)); // another user's plan stays
    }
}
