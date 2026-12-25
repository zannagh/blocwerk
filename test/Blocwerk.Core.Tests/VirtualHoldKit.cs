// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Automation;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>The controllers, seeds and answer checks shared by the virtual hold and border route tests.</summary>
internal static class VirtualHoldKit
{
    public static DeviceVirtualHoldsController HoldsApi(PanelCropFixture f)
    {
        var (walls, journal) = Walls(f.Harness);
        return Signed(new DeviceVirtualHoldsController(
            walls, f.Harness.DbContextFactory, f.Harness.CurrentUser, AutomationApiFixture.Audit(f.Harness, journal)));
    }

    public static DeviceWallBorderController Border(WallTestHarness h)
    {
        var (walls, journal) = Walls(h);
        return Signed(new DeviceWallBorderController(walls, h.DbContextFactory, h.CurrentUser, AutomationApiFixture.Audit(h, journal)));
    }

    public static T Body<T>(string json) => JsonSerializer.Deserialize<T>(json, JsonSerializerOptions.Web)!;

    /// <summary>A virtual hold of the fixture's centre panel (or as <paramref name="change"/> makes it).</summary>
    public static async Task<Guid> AddVirtualAsync(PanelCropFixture f, double x = 0.3, Action<Hold>? change = null)
    {
        var hold = new Hold
        {
            WallId = f.Harness.WallId, WallPanelId = f.PanelId, X = x, Y = 0.3, Radius = 0.02, IsVirtual = true, Generation = 0,
        };
        change?.Invoke(hold);
        await using var db = f.Harness.CreateContext();
        db.Holds.Add(hold);
        await db.SaveChangesAsync();
        return hold.Id;
    }

    /// <summary>A second wall of the same owner.</summary>
    public static async Task<Guid> AddWallAsync(WallTestHarness h)
    {
        var wall = new Wall { Name = "Other", OwnerId = h.Owner.Id };
        await using var db = h.CreateContext();
        db.Walls.Add(wall);
        await db.SaveChangesAsync();
        return wall.Id;
    }

    public static async Task<Hold?> FindAsync(WallTestHarness h, Guid id)
    {
        await using var db = h.CreateContext();
        return await db.Holds.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id);
    }

    public static async Task<User> OutsiderAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var user = new User { Identifier = "outsider@test", DisplayName = "Outsider" };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    public static T Answer<T>(IActionResult result, int status = 200)
    {
        var answer = Assert.IsAssignableFrom<ObjectResult>(result);
        Assert.Equal(status, answer.StatusCode ?? 200);
        return Assert.IsType<T>(answer.Value);
    }

    public static void Refused(IActionResult result, int status, string message) =>
        Assert.Equal(message, Answer<ApiErrorResponse>(result, status).Message);

    private static (IWallService Walls, ChangeJournal Journal) Walls(WallTestHarness h)
    {
        var journal = AutomationApiFixture.Journal(h);
        var journalled = new JournallingDbContextFactory(h.DbContextFactory.ConnectionString, journal);
        return (new WallService(journalled, h.CurrentUser, h.HoldDetection, h.ActivityLog, NullLogger<WallService>.Instance), journal);
    }

    private static T Signed<T>(T controller)
        where T : ControllerBase
    {
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } };
        return controller;
    }
}
