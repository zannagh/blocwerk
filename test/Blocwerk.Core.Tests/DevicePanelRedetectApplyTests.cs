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
using Microsoft.Extensions.Logging.Abstractions;

using static Blocwerk.Core.Tests.RedetectControllerKit;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>POST …/redetect/{planId}/apply</c>: the accepted keys are required, so the stale check always runs; a panel gone
/// since the plan is 404 and a wall whose holds another update holds is 409.
/// </summary>
public sealed class DevicePanelRedetectApplyTests
{
    [Fact]
    public async Task AnApplyWithoutAccepted_Is400_AndKeepsThePlan()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var (store, runner, planId) = await ReadyAsync(f, f.PanelId);

        Refused(await Controller(f, store, runner).Apply(f.Harness.WallId, f.PanelId, planId, null, default), 400, DevicePanelRedetectController.AcceptedRequired);
        Refused(await Controller(f, store, runner).Apply(f.Harness.WallId, f.PanelId, planId, new DeviceRedetectApplyRequest(), default), 400, DevicePanelRedetectController.AcceptedRequired);
        Assert.NotNull(store.Find(planId, f.Harness.Owner.Id, f.Harness.WallId, f.PanelId));
    }

    /// <summary>Through the production planner: a new hold accepted after another run added it already is stale, not written twice.</summary>
    [Fact]
    public async Task AnAcceptedProposalWhoseHoldsChangedSince_IsStale_AndNotWritten()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        RedetectRun.Detects(f.Harness, new DetectedHold(0.2, 0.2, 0.02, "blue", 0.95));
        var (store, runner) = Real(f);
        var planId = Value<DeviceRedetectStateResponse>(await Controller(f, store, runner).Start(f.Harness.WallId, f.PanelId, default), 202).PlanId;
        await store.Find(planId, f.Harness.Owner.Id, f.Harness.WallId, f.PanelId)!.Done;
        var plan = store.Find(planId, f.Harness.Owner.Id, f.Harness.WallId, f.PanelId)!.Plan!;
        var newHold = Assert.Single(plan.Proposals, p => p.Kind == RedetectProposalKind.NewHold);

        Assert.Equal(1, (await RedetectRun.Service(f.Harness).RunAsync(f.Harness.WallId, f.PanelId)).NewHolds);
        var done = Value<PanelRedetectSummary>(await Controller(f, store, runner).Apply(
            f.Harness.WallId, f.PanelId, planId, new DeviceRedetectApplyRequest { Accepted = [newHold.Key] }, default), 200);

        Assert.Equal(0, done.NewHolds);
        Assert.Equal(new[] { newHold.Key }, done.Stale);
    }

    [Fact]
    public async Task APanelDeletedBeforeTheApply_Gets404()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var panel = await AddPanelAsync(f);
        var (store, runner, planId) = await ReadyAsync(f, panel);
        await using (var db = f.Harness.CreateContext())
        {
            await db.WallPanels.Where(p => p.Id == panel).ExecuteDeleteAsync();
        }

        Refused(await Controller(f, store, runner).Apply(f.Harness.WallId, panel, planId, None, default), 404);
    }

    [Fact]
    public async Task AnApplyWhileAnotherUpdateHoldsTheWall_Is409()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var (store, runner, planId) = await ReadyAsync(f, f.PanelId);

        using (WallHoldWriteLock.TryAcquire(f.Harness.WallId, "held by the test"))
        {
            Refused(await Controller(f, store, runner).Apply(f.Harness.WallId, f.PanelId, planId, None, default), 409, PanelRedetectService.Busy);
        }
    }

    /// <summary>Through the production planner: a plan whose panel lost its photo since is refused with why, not applied as nothing.</summary>
    [Fact]
    public async Task APanelWhosePhotoWasRemovedSinceThePlan_Is409_WithWhy()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        RedetectRun.Detects(f.Harness, new DetectedHold(0.2, 0.2, 0.02, "blue", 0.95));
        var (store, runner) = Real(f);
        var planId = Value<DeviceRedetectStateResponse>(await Controller(f, store, runner).Start(f.Harness.WallId, f.PanelId, default), 202).PlanId;
        await store.Find(planId, f.Harness.Owner.Id, f.Harness.WallId, f.PanelId)!.Done;
        await using (var db = f.Harness.CreateContext())
        {
            await db.WallPanels.Where(p => p.Id == f.PanelId).ExecuteUpdateAsync(u => u.SetProperty(p => p.Photo, (byte[]?)null));
        }

        Refused(await Controller(f, store, runner).Apply(f.Harness.WallId, f.PanelId, planId, None, default), 409, PanelRedetectService.PanelNotLive);
    }
}
