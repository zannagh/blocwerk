// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.Health;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>The Apple Health routes as one user's phone calls them.</summary>
internal static class HealthWorld
{
    public static HealthTimeService Health(this SessionHistoryWorld w, User? user = null) => new(
        w.Harness.DbContextFactory, MeProfileControllerTests.RealCurrentUser(w.Harness, user ?? w.Harness.Owner), w.Clock);

    public static MeHealthController Phone(this SessionHistoryWorld w, User? user = null) => new(w.Health(user))
    {
        ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
    };

    /// <summary>A climb of an hour that ended an hour ago, logged at its start and end.</summary>
    public static async Task<Guid> ClimbAsync(this SessionHistoryWorld w)
    {
        var start = w.Clock.GetUtcNow();
        var id = await w.LogAsync(start);
        await w.LogAsync(w.After(TimeSpan.FromHours(1)));
        w.After(TimeSpan.FromHours(1));
        return id;
    }

    public static async Task<Activity> ActivityAsync(this SessionHistoryWorld w, Guid id)
    {
        await using var db = w.Harness.CreateContext();
        return await db.Activities.AsNoTracking().SingleAsync(a => a.Id == id);
    }

    /// <summary>Sends a workout against the activity as it is now.</summary>
    public static async Task<IActionResult> SendAsync(
        this SessionHistoryWorld w, Guid id, DateTimeOffset start, DateTimeOffset end, int? effort = null, User? user = null)
    {
        var revision = (await w.ActivityAsync(id)).Revision;
        return await w.Phone(user).SetTime(id, new HealthTimeRequest { Revision = revision, Start = start, End = end, Effort = effort });
    }

    public static string? Reason(IActionResult result) => ((result as ConflictObjectResult)?.Value as HealthRefusalResponse)?.Reason;
}
