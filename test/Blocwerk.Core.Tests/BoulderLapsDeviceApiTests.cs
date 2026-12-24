// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>What the app reads of a circuit: the laps of a boulder's activity rows, the lap grades of today's project.</summary>
public sealed class BoulderLapsDeviceApiTests
{
    [Fact]
    public async Task ABouldersActivity_CarriesTheLaps_ForMembersOnly_AsOnTheWeb()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var circuit = await VisitFixture.SeedBoulderAsync(h, h.WallId);
        await MakeCircuitAsync(h, circuit);
        await h.AttemptService.LogAttemptAsync(circuit, AttemptType.Send, laps: 3);
        await h.AttemptService.LogAttemptAsync(circuit, AttemptType.Attempt);

        h.ActingUser = await h.AddMemberAsync("member@test", WallRole.Member);
        var forMember = await ActivityAsync(h, circuit);
        Assert.Equal(3, Assert.Single(forMember, r => r.Details == "Send").Laps);
        Assert.Null(Assert.Single(forMember, r => r.Details == "Attempt").Laps);

        h.ActingUser = await h.AddMemberAsync("guest@test", WallRole.Guest);
        var forGuest = await ActivityAsync(h, circuit);
        Assert.Equal(2, forGuest.Count(r => r.Type == nameof(ActivityType.AttemptLogged)));
        Assert.All(forGuest, r => Assert.Null(r.Laps));
    }

    [Fact]
    public async Task TodaysProject_CarriesTheLapGradesOfACircuit()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var session = await w.StartAsync();
        Assert.Null((await SetProjectAsync(w, session.Id)).LapGrades);

        await MakeCircuitAsync(w.Harness, w.BoulderId);

        var project = await SetProjectAsync(w, session.Id);
        Assert.Equal("5", project.Grade);
        Assert.Equal(["6A", "6B"], project.LapGrades);
    }

    private static async Task MakeCircuitAsync(WallTestHarness h, Guid boulderId)
    {
        await using var db = h.CreateContext();
        var boulder = await db.Boulders.SingleAsync(b => b.Id == boulderId);
        boulder.Grade = "5";
        boulder.LapGrades = ["6A", "6B"];
        await db.SaveChangesAsync();
    }

    private static async Task<IReadOnlyList<DeviceActivityItem>> ActivityAsync(WallTestHarness h, Guid boulderId)
    {
        var controller = new DeviceWallReadsController(h.DbContextFactory, h.CurrentUser)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() },
            },
        };
        var activity = new ActivityLogService(h.DbContextFactory, h.CurrentUser);
        var answer = await controller.GetBoulderActivity(h.WallId, boulderId, activity, h.BoulderService);
        return Assert.IsType<DeviceActivityPage>(Assert.IsType<OkObjectResult>(answer).Value).Items;
    }

    private static async Task<SessionProjectResponse> SetProjectAsync(SessionHistoryWorld w, Guid sessionId)
    {
        var answer = await w.EditController(w.Harness.Owner).SetProject(sessionId, new SessionProjectRequest { BoulderId = w.BoulderId });
        return Assert.IsType<SessionResponse>(Assert.IsType<OkObjectResult>(answer).Value).Project!;
    }
}
