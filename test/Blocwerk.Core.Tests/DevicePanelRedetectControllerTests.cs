// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Redetect;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>/api/v1/walls/{w}/panels/{p}/redetect</c>: the hold editor's re-detect for the companion app. The hold editors plan
/// (the detector runs, the plan is kept for its owner and panel) and apply the accepted proposals or discard the plan;
/// members and guests get 403, other accounts 404, and a plan that is not the caller's, not this panel's, applied or
/// discarded is 404.
/// </summary>
public sealed class DevicePanelRedetectControllerTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(WallRole.Admin)]
    [InlineData(WallRole.Moderator)]
    public async Task TheHoldEditors_PlanAndApplyANewHold_AndThePlanIsUsedOnce(WallRole? role)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        if (role is { } r)
        {
            f.Harness.ActingUser = await f.Harness.AddMemberAsync($"{r}@test", r);
        }

        RedetectRun.Detects(f.Harness, new DetectedHold(0.2, 0.2, 0.02, "blue", 0.95));
        var store = new RedetectPlanStore();
        var plan = Ok(await Controller(f, store).Plan(f.Harness.WallId, f.PanelId, default));

        Assert.NotNull(plan.PlanId);
        var newHold = Assert.Single(plan.Proposals, p => p.Kind == nameof(RedetectProposalKind.NewHold));
        Assert.All(newHold.Detections, i => Assert.InRange(i, 0, plan.Detections.Count - 1));

        var done = Ok(await Controller(f, store).Apply(
            f.Harness.WallId, f.PanelId, plan.PlanId!.Value, new DeviceRedetectApplyRequest { Accepted = [newHold.Key] }, default));
        Assert.Equal(1, done.NewHolds);
        await using (var db = f.Harness.CreateContext())
        {
            Assert.Equal(3, await db.Holds.CountAsync(h => h.WallPanelId == f.PanelId));
        }

        Refused((await Controller(f, store).Apply(f.Harness.WallId, f.PanelId, plan.PlanId.Value, null, default)).Result, 404, DevicePanelRedetectController.PlanGone);
    }

    [Theory]
    [InlineData(WallRole.Member)]
    [InlineData(WallRole.Guest)]
    public async Task AMemberWhoIsNoEditor_Gets403_AndTheDetectorDoesNotRun(WallRole role)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        f.Harness.ActingUser = await f.Harness.AddMemberAsync($"{role}@test", role);

        Refused((await Controller(f, new RedetectPlanStore()).Plan(f.Harness.WallId, f.PanelId, default)).Result, 403, DevicePanelRedetectController.EditorsOnly);
        _ = f.Harness.HoldDetection.DidNotReceiveWithAnyArgs().DetectHoldsAsync(default!, default);
    }

    [Fact]
    public async Task AnotherAccount_AndAnUnknownWall_Get404()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var store = new RedetectPlanStore();
        var unknown = await Controller(f, store).Plan(Guid.NewGuid(), f.PanelId, default);
        f.Harness.ActingUser = await OutsiderAsync(f.Harness);

        Assert.IsType<NotFoundResult>(unknown.Result);
        Assert.IsType<NotFoundResult>((await Controller(f, store).Plan(f.Harness.WallId, f.PanelId, default)).Result);
        Assert.IsType<NotFoundResult>(await Controller(f, store).Discard(f.Harness.WallId, f.PanelId, Guid.NewGuid(), default));
    }

    [Fact]
    public async Task APlanIsOnlyItsOwnersForItsPanel_AndADiscardedOneIsGone()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        RedetectRun.Detects(f.Harness, new DetectedHold(0.2, 0.2, 0.02, "blue", 0.95));
        var store = new RedetectPlanStore();
        var planId = Ok(await Controller(f, store).Plan(f.Harness.WallId, f.PanelId, default)).PlanId!.Value;

        Refused((await Controller(f, store).Apply(f.Harness.WallId, Guid.NewGuid(), planId, null, default)).Result, 404);
        var owner = f.Harness.ActingUser;
        f.Harness.ActingUser = await f.Harness.AddMemberAsync("admin@test", WallRole.Admin);
        Refused((await Controller(f, store).Apply(f.Harness.WallId, f.PanelId, planId, null, default)).Result, 404);
        Assert.IsType<NoContentResult>(await Controller(f, store).Discard(f.Harness.WallId, f.PanelId, planId, default)); // not theirs: a no-op

        f.Harness.ActingUser = owner;
        Assert.IsType<NoContentResult>(await Controller(f, store).Discard(f.Harness.WallId, f.PanelId, planId, default));
        Refused((await Controller(f, store).Apply(f.Harness.WallId, f.PanelId, planId, null, default)).Result, 404);
        await using var db = f.Harness.CreateContext();
        Assert.Equal(2, await db.Holds.CountAsync(h => h.WallPanelId == f.PanelId));
    }

    [Fact]
    public void TheStore_ForgetsExpiredPlans_KeepsOnePerUserAndPanel_AndCapsTheTotal()
    {
        var clock = new VisitTestClock(DateTimeOffset.UtcNow);
        var store = new RedetectPlanStore(clock);
        var (user, wall, panel) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        var (first, _) = store.Add(user, Plan(wall, panel));
        var (second, _) = store.Add(user, Plan(wall, panel));
        Assert.Null(store.Find(first, user, wall, panel)); // replaced by the newer plan of the same panel
        Assert.NotNull(store.Find(second, user, wall, panel));
        Assert.Null(store.Find(second, Guid.NewGuid(), wall, panel));

        clock.Advance(RedetectPlanStore.Lifetime);
        Assert.Null(store.Find(second, user, wall, panel));

        var kept = new List<Guid>();
        for (var i = 0; i < RedetectPlanStore.MaxPlans + 5; i++)
        {
            clock.Advance(TimeSpan.FromMilliseconds(1));
            kept.Add(store.Add(Guid.NewGuid(), Plan(wall, panel)).Id);
        }

        Assert.Equal(RedetectPlanStore.MaxPlans, kept.Count(store.Contains));
        Assert.All(kept.Take(5), id => Assert.False(store.Contains(id))); // the oldest went first
    }

    private static PanelRedetectPlan Plan(Guid wallId, Guid panelId) =>
        new(wallId, panelId, [], new PanelRedetectSummary(0, 0, 0, 0, [], 0, 0, 0, 0));

    private static T Ok<T>(ActionResult<T> result) => Assert.IsAssignableFrom<T>(Assert.IsType<OkObjectResult>(result.Result).Value);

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

    private static DevicePanelRedetectController Controller(PanelCropFixture f, RedetectPlanStore store) =>
        new(RedetectRun.Service(f.Harness), store, f.Harness.DbContextFactory, f.Harness.CurrentUser)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
        };
}
