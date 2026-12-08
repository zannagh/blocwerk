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

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>/api/v1/walls/{w}/panels/{p}/redetect</c>: re-detect for the companion app without a long request. Starting answers
/// 202 and the plan runs in the background as its starter (its own scope and cancellation); polling shows Running, Ready
/// or Failed; apply takes a ready plan; discard and a newer plan cancel a running one; the server runs at most two
/// detector runs and queues a few more, refusing the rest with 429.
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
        Refused(await Controller(f, store, runner).Apply(f.Harness.WallId, f.PanelId, started.PlanId, null, default), 404, DevicePanelRedetectController.PlanGone);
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

        Refused(await Controller(f, store, runner).Apply(f.Harness.WallId, f.PanelId, planId, null, default), 409, DevicePanelRedetectController.NotReady);
        planner.Runs[0].Run.SetException(new UserFacingException("Re-detect is turned off on this server."));
        await store.Find(planId, f.Harness.Owner.Id, f.Harness.WallId, f.PanelId)!.Done;

        var failed = Value<DeviceRedetectStateResponse>(await Controller(f, store, runner).Get(f.Harness.WallId, f.PanelId, planId, default), 200);
        Assert.Equal(("Failed", "Re-detect is turned off on this server."), (failed.State, failed.Message));
        Refused(await Controller(f, store, runner).Apply(f.Harness.WallId, f.PanelId, planId, null, default), 409);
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
        await planner.WaitForRunsAsync();

        Assert.True(planner.Runs[0].Token.IsCancellationRequested);
        Assert.False(planner.Runs[1].Token.IsCancellationRequested);
        Refused(await Controller(f, store, runner).Get(f.Harness.WallId, f.PanelId, first, default), 404);
        Assert.Equal("Running", Value<DeviceRedetectStateResponse>(await Controller(f, store, runner).Get(f.Harness.WallId, f.PanelId, second, default), 200).State);
    }

    /// <summary>Two detector runs at once and one waiting (in this test): a fourth is 429, and the waiting one runs when a slot frees.</summary>
    [Fact]
    public async Task TheServer_RunsTwoAtOnce_QueuesTheNext_AndRefusesBeyondTheQueue()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var planner = new ControlledRedetectPlanner();
        var store = new RedetectPlanStore();
        var runner = new RedetectPlanRunner(store, planner, NullLogger<RedetectPlanRunner>.Instance, maxConcurrent: 2, maxQueued: 1);
        var panels = new[] { f.PanelId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };

        for (var i = 0; i < 3; i++)
        {
            Value<DeviceRedetectStateResponse>(await Controller(f, store, runner).Start(f.Harness.WallId, panels[i], default), 202);
        }

        await planner.WaitForRunsAsync(2);
        Refused(await Controller(f, store, runner).Start(f.Harness.WallId, panels[3], default), 429, DevicePanelRedetectController.Busy);
        Assert.Equal(2, planner.Runs.Count); // the third waits for a slot

        planner.Runs[0].Run.SetResult(ControlledRedetectPlanner.Empty(f.Harness.WallId, panels[0]));
        await planner.WaitForRunsAsync();
        Assert.Equal(3, planner.Runs.Count);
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
    public void TheStore_CancelsAReplacedPlan_ForgetsExpiredOnes_AndCapsTheTotal()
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

        var kept = new List<Guid>();
        for (var i = 0; i < RedetectPlanStore.MaxPlans + 5; i++)
        {
            clock.Advance(TimeSpan.FromMilliseconds(1));
            kept.Add(store.Add(Guid.NewGuid(), wall, panel).Id);
        }

        Assert.Equal(RedetectPlanStore.MaxPlans, kept.Count(store.Contains));
        Assert.All(kept.Take(5), id => Assert.False(store.Contains(id))); // the oldest went first
    }

    private static (RedetectPlanStore Store, RedetectPlanRunner Runner) Fake(IRedetectPlanner planner)
    {
        var store = new RedetectPlanStore();
        return (store, new RedetectPlanRunner(store, planner, NullLogger<RedetectPlanRunner>.Instance));
    }

    /// <summary>The production planner over the harness's database and stub detector, in a scope of its own.</summary>
    private static (RedetectPlanStore Store, RedetectPlanRunner Runner) Real(PanelCropFixture f)
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IDbContextFactory<BlocwerkDbContext>>(f.Harness.DbContextFactory)
            .AddSingleton(f.Harness.HoldDetection)
            .AddSingleton(new HoldSamenessOptions())
            .BuildServiceProvider();
        return Fake(new ScopedRedetectPlanner(services.GetRequiredService<IServiceScopeFactory>()));
    }

    private static T Value<T>(IActionResult result, int status)
    {
        var answer = Assert.IsAssignableFrom<ObjectResult>(result);
        Assert.Equal(status, answer.StatusCode ?? 200);
        return Assert.IsType<T>(answer.Value);
    }

    private static void Refused(IActionResult? result, int status, string? message = null)
    {
        var refused = Assert.IsAssignableFrom<ObjectResult>(result);
        Assert.Equal(status, refused.StatusCode);
        var error = Assert.IsType<ApiErrorResponse>(refused.Value);
        if (message is not null)
        {
            Assert.Equal(message, error.Message);
        }
    }

    private static async Task<User> OutsiderAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var user = new User { Identifier = "outsider@test", DisplayName = "Outsider" };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private static DevicePanelRedetectController Controller(PanelCropFixture f, RedetectPlanStore store, RedetectPlanRunner runner) =>
        new(RedetectRun.Service(f.Harness), runner, store, f.Harness.DbContextFactory, f.Harness.CurrentUser)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
        };
}
