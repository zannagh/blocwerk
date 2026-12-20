// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// Where a gym session is read: the routes that existed before gyms always name a wall, so they answer as if no session
/// were open; the gym routes read, keep and end it. And what reading a session leaves alone.
/// </summary>
public sealed class GymSessionRouteTests
{
    [Fact]
    public async Task TheOldSessionRoutes_NeverAnswerAGymSession_TheGymRoutesDo()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var ((gymId, _), (otherGym, _)) = (await GymKit.GymAsync(w.Harness), await GymKit.GymAsync(w.Harness, "Other"));
        var owner = w.Harness.Owner;
        var api = new DeviceGymAscentsController(GymKit.AscentsAs(w.Harness, owner), w.Sessions, w.Progression);
        var session = await w.Sessions.StartGymSessionAsync(gymId);

        Assert.IsType<NotFoundObjectResult>(await new MeSessionsController(w.Sessions).GetActive());
        Assert.IsType<NotFoundObjectResult>(await w.EditController(owner).Keep(session.Id));
        Assert.IsType<NotFoundObjectResult>(await w.EditController(owner).SetProject(session.Id, new SessionProjectRequest { BoulderId = w.BoulderId }));
        Assert.IsType<NotFoundObjectResult>(await w.Controller(owner).Finish(session.Id));
        Assert.Null((await w.SessionAsync(session.Id)).EndedAt);

        var read = Ok<SessionResponse>(await api.ActiveSession());
        var kept = Ok<SessionResponse>(await api.KeepSession(gymId, session.Id));
        Assert.Equal((session.Id, (Guid?)null, (Guid?)gymId, "Blockhaus"), (read.Id, read.WallId, read.GymId, read.GymName));
        Assert.Equal(((Guid?)gymId, "Blockhaus"), (kept.GymId, kept.GymName));
        Assert.Equal(404, Assert.IsType<ObjectResult>(await api.KeepSession(otherGym, session.Id)).StatusCode);

        var onWall = await w.StartAsync();
        var old = Assert.IsType<SessionResponse>(Assert.IsType<OkObjectResult>(await new MeSessionsController(w.Sessions).GetActive()).Value);
        Assert.Equal((onWall.Id, (Guid?)w.Harness.WallId, (Guid?)null), (old.Id, old.WallId, old.GymId));
        Assert.Equal(404, Assert.IsType<ObjectResult>(await api.ActiveSession()).StatusCode);
        Assert.Equal(404, Assert.IsType<ObjectResult>(await api.KeepSession(gymId, onWall.Id)).StatusCode);
    }

    [Fact]
    public async Task ReadingAndClosingAGymSession_NeverWritesItsGym()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var (gymId, _) = await GymKit.GymAsync(w.Harness);
        var started = await w.Sessions.StartGymSessionAsync(gymId);
        var live = await w.Sessions.GetActiveSessionAsync();
        var kept = (await w.Sessions.KeepSessionAsync(started.Id, gymId)).Session;
        foreach (var read in new[] { started, live, kept })
        {
            Assert.Equal("Blockhaus", read!.GymName);
            Assert.Null(read.Gym);
        }

        // An admin renames the gym while the session is open; closing the session must not put the old row back.
        await using (var db = w.Harness.CreateContext())
        {
            await db.Gyms.Where(g => g.Id == gymId).ExecuteUpdateAsync(s => s.SetProperty(g => g.Name, "Renamed"));
        }

        w.After(TimeSpan.FromHours(5));
        Assert.Null(await w.Sessions.GetActiveSessionAsync());

        await using var after = w.Harness.CreateContext();
        Assert.Equal("Renamed", (await after.Gyms.SingleAsync(g => g.Id == gymId)).Name);
        Assert.True((await w.SessionAsync(started.Id)).AutoClosed);
    }

    [Fact]
    public async Task AClimbOnOneOfTheGymsWalls_KeepsAGymSessionLive()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var (gymId, _) = await GymKit.GymAsync(w.Harness);
        var session = await w.Sessions.StartGymSessionAsync(gymId);
        await w.LogAsync(w.After(TimeSpan.FromHours(3)));
        w.After(TimeSpan.FromHours(3));

        // The wall is no part of the gym yet: its tick says nothing about the gym session.
        Assert.Null(await w.Sessions.GetActiveSessionAsync());

        await GymKit.PutWallIntoAsync(w.Harness, gymId);
        var second = await w.Sessions.StartGymSessionAsync(gymId);
        var tick = w.After(TimeSpan.FromHours(3));
        await w.LogAsync(tick);
        w.After(TimeSpan.FromHours(3));
        var live = await w.Sessions.GetActiveSessionAsync();

        Assert.True((await w.SessionAsync(session.Id)).AutoClosed);
        Assert.Equal((second.Id, (DateTimeOffset?)tick.Add(ActivityGrouping.Gap)), (live!.Id, live.ClosesAt));
    }

    [Fact]
    public async Task AReplayKey_BelongsToOnePlace_AndAnswersItsSessionOnceTheGymIsHidden()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var (gymId, _) = await GymKit.GymAsync(w.Harness);
        var (gymKey, wallKey) = (Guid.NewGuid(), Guid.NewGuid());
        var inGym = await w.Sessions.StartGymSessionAsync(gymId, gymKey);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => w.Sessions.StartSessionAsync(w.Harness.WallId, gymKey));
        Assert.Null((await w.SessionAsync(inGym.Id)).EndedAt);
        await GymKit.HideAsync(w.Harness, gymId);
        Assert.Equal(inGym.Id, (await w.Sessions.StartGymSessionAsync(gymId, gymKey)).Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => w.Sessions.StartGymSessionAsync(gymId, Guid.NewGuid()));

        await w.Sessions.StartSessionAsync(w.Harness.WallId, wallKey);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => w.Sessions.StartGymSessionAsync(gymId, wallKey));
    }

    [Fact]
    public async Task AllMyClimbs_AreListedAndDeletedWithoutAGym_AlsoThoseOfADeletedGym()
    {
        using var h = new WallTestHarness();
        var (sam, kim) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "kim"));
        var ((gone, _), (stays, _)) = (await GymKit.GymAsync(h, "Gone"), await GymKit.GymAsync(h, "Stays"));
        var orphan = await GymKit.AscentsAs(h, sam).LogAsync(gone, "6B", AttemptType.Send);
        var other = await GymKit.AscentsAs(h, sam).LogAsync(stays, "6C", AttemptType.Send);
        await using (var db = h.CreateContext())
        {
            db.Gyms.Remove(await db.Gyms.SingleAsync(g => g.Id == gone));
            await db.SaveChangesAsync();
        }

        var mine = new MeGymAscentsController(GymKit.AscentsAs(h, sam));
        var listed = System.Text.Json.JsonSerializer.Serialize(Assert.IsType<OkObjectResult>(await mine.List(ct: default)).Value);
        Assert.Contains(orphan.Id.ToString(), listed);
        Assert.Contains(other.Id.ToString(), listed);
        Assert.Null(Assert.Single((await GymKit.AscentsAs(h, sam).ListMineAsync(null, 0, 20)).Ascents, a => a.Id == orphan.Id).GymId);
        Assert.Empty((await GymKit.AscentsAs(h, kim).ListMineAsync(null, 0, 20)).Ascents);

        Assert.Equal(404, Assert.IsType<ObjectResult>(await new MeGymAscentsController(GymKit.AscentsAs(h, kim)).Delete(orphan.Id, default)).StatusCode);
        Assert.IsType<NoContentResult>(await mine.Delete(orphan.Id, default));
        Assert.Equal(other.Id, Assert.Single((await GymKit.AscentsAs(h, sam).ListMineAsync(null, 0, 20)).Ascents).Id);
    }

    private static T Ok<T>(IActionResult result) => Assert.IsAssignableFrom<T>(Assert.IsType<OkObjectResult>(result).Value);
}
