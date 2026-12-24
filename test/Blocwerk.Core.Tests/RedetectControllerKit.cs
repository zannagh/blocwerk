// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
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

/// <summary>The controller, stores, planners and assertions the re-detect controller tests share.</summary>
internal static class RedetectControllerKit
{
    internal static (RedetectPlanStore Store, RedetectPlanRunner Runner) Fake(IRedetectPlanner planner)
    {
        var store = new RedetectPlanStore();
        return (store, new RedetectPlanRunner(store, planner, NullLogger<RedetectPlanRunner>.Instance));
    }

    /// <summary>The production planner over the harness's database and stub detector, in a scope of its own.</summary>
    internal static (RedetectPlanStore Store, RedetectPlanRunner Runner) Real(PanelCropFixture f)
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IDbContextFactory<BlocwerkDbContext>>(f.Harness.DbContextFactory)
            .AddSingleton(f.Harness.HoldDetection)
            .AddSingleton(new HoldSamenessOptions())
            .BuildServiceProvider();
        return Fake(new ScopedRedetectPlanner(services.GetRequiredService<IServiceScopeFactory>()));
    }

    internal static DeviceRedetectApplyRequest None => new() { Accepted = [] };

    /// <summary>A ready, empty plan for <paramref name="panelId"/>, from a planner the test finishes.</summary>
    internal static async Task<(RedetectPlanStore Store, RedetectPlanRunner Runner, Guid PlanId)> ReadyAsync(PanelCropFixture f, Guid panelId)
    {
        var planner = new ControlledRedetectPlanner();
        var (store, runner) = Fake(planner);
        var planId = Value<DeviceRedetectStateResponse>(await Controller(f, store, runner).Start(f.Harness.WallId, panelId, default), 202).PlanId;
        await planner.WaitForRunsAsync();
        planner.Runs[0].Run.SetResult(ControlledRedetectPlanner.Empty(f.Harness.WallId, panelId));
        await store.Find(planId, f.Harness.ActingUser.Id, f.Harness.WallId, panelId)!.Done;
        return (store, runner, planId);
    }

    internal static async Task<Guid> AddPanelAsync(PanelCropFixture f)
    {
        await using var db = f.Harness.CreateContext();
        var col = await db.WallPanels.Where(p => p.WallId == f.Harness.WallId).MaxAsync(p => p.Col) + 1;
        var panel = new WallPanel { WallId = f.Harness.WallId, Col = col, Row = 0, Generation = 0, Photo = PanelCropFixture.Jpeg(40, 30), PhotoContentType = "image/jpeg" };
        db.WallPanels.Add(panel);
        await db.SaveChangesAsync();
        return panel.Id;
    }

    internal static T Value<T>(IActionResult result, int status)
    {
        var answer = Assert.IsAssignableFrom<ObjectResult>(result);
        Assert.Equal(status, answer.StatusCode ?? 200);
        return Assert.IsType<T>(answer.Value);
    }

    internal static void Refused(IActionResult? result, int status, string? message = null)
    {
        var refused = Assert.IsAssignableFrom<ObjectResult>(result);
        Assert.Equal(status, refused.StatusCode);
        var error = Assert.IsType<ApiErrorResponse>(refused.Value);
        if (message is not null)
        {
            Assert.Equal(message, error.Message);
        }
    }

    internal static async Task<User> OutsiderAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var user = new User { Identifier = "outsider@test", DisplayName = "Outsider" };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    internal static DevicePanelRedetectController Controller(
        PanelCropFixture f, RedetectPlanStore store, RedetectPlanRunner runner, BlocwerkSettings? settings = null) =>
        new(RedetectRun.Service(f.Harness), runner, store, f.Harness.DbContextFactory, f.Harness.CurrentUser, settings ?? new BlocwerkSettings())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
        };
}
