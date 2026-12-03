// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>Today's project of a live session and "still climbing": the owner's own, and nobody else's.</summary>
public sealed class SessionProjectTests
{
    [Fact]
    public async Task AProject_IsSet_Read_Replaced_AndCleared()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var session = await w.StartAsync();
        var controller = w.EditController(w.Harness.Owner);

        var set = Session(await controller.SetProject(session.Id, Wants(w.BoulderId)));
        Assert.Equal(new SessionProjectResponse(w.BoulderId, w.Harness.WallId, "Traverse", null), set.Project);
        Assert.Equal("Test Wall", set.WallName);
        Assert.Equal(w.BoulderId, (await w.Sessions.GetActiveSessionAsync())!.Project!.BoulderId);

        var second = await AddBoulderAsync(w, w.Harness.WallId);
        Assert.Equal(second, Session(await controller.SetProject(session.Id, Wants(second))).Project!.BoulderId);
        Assert.Null(Session(await controller.SetProject(session.Id, Wants(null))).Project);
    }

    [Fact]
    public async Task ABoulderOfAnotherWall_OrAnArchivedOrUnknownOne_IsA409()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var session = await w.StartAsync();
        var controller = w.EditController(w.Harness.Owner);
        Guid otherWall;
        await using (var db = w.Harness.CreateContext())
        {
            var wall = new Wall { Name = "Other", OwnerId = w.Harness.Owner.Id };
            wall.Members.Add(new WallMember { UserId = w.Harness.Owner.Id, Role = WallRole.Admin });
            db.Walls.Add(wall);
            await db.SaveChangesAsync();
            otherWall = wall.Id;
        }

        Assert.IsType<ConflictObjectResult>(await controller.SetProject(session.Id, Wants(await AddBoulderAsync(w, otherWall))));
        Assert.IsType<ConflictObjectResult>(await controller.SetProject(session.Id, Wants(await AddBoulderAsync(w, w.Harness.WallId, archived: true))));
        Assert.IsType<ConflictObjectResult>(await controller.SetProject(session.Id, Wants(Guid.NewGuid())));
        Assert.Null((await w.SessionAsync(session.Id)).ProjectBoulderId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AProjectArchivedOrDeletedLater_ReadsAsNull(bool deleted)
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var session = await w.StartAsync();
        await w.Sessions.SetProjectAsync(session.Id, w.BoulderId);

        await using (var db = w.Harness.CreateContext())
        {
            var boulder = await db.Boulders.SingleAsync(b => b.Id == w.BoulderId);
            boulder.IsArchived = true;
            if (deleted)
            {
                db.Boulders.Remove(boulder);
            }

            await db.SaveChangesAsync();
        }

        Assert.Null((await w.Sessions.GetActiveSessionAsync())!.Project);
    }

    [Fact]
    public async Task SomeoneElsesSession_IsA404_AndUntouched()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var session = await w.StartAsync();
        var other = await w.Harness.AddMemberAsync("other@test", WallRole.Admin);
        var controller = w.EditController(other);

        Assert.IsType<NotFoundObjectResult>(await controller.SetProject(session.Id, Wants(w.BoulderId)));
        Assert.IsType<NotFoundObjectResult>(await controller.Keep(session.Id));
        Assert.IsType<NotFoundObjectResult>(await controller.Keep(Guid.NewGuid()));
        var stored = await w.SessionAsync(session.Id);
        Assert.Null(stored.ProjectBoulderId);
        Assert.Null(stored.KeptAt);
    }

    [Fact]
    public async Task AnEndedSession_IsA409()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var session = await w.StartAsync();
        var controller = w.EditController(w.Harness.Owner);
        w.Clock.Advance(TimeSpan.FromMinutes(20));

        // The other device ends it.
        await w.Sessions.FinishSessionAsync(session.Id);

        Assert.IsType<ConflictObjectResult>(await controller.SetProject(session.Id, Wants(w.BoulderId)));
        Assert.IsType<ConflictObjectResult>(await controller.Keep(session.Id));
    }

    [Fact]
    public async Task FinishingWithAProject_KeepsIt_AndEntersTheHistory()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var session = await w.StartAsync();
        await w.Sessions.SetProjectAsync(session.Id, w.BoulderId);
        w.Clock.Advance(TimeSpan.FromMinutes(45));

        var finished = Assert.IsType<SessionFinishResponse>(
            Assert.IsType<OkObjectResult>(await w.Controller(w.Harness.Owner).Finish(session.Id)).Value);

        Assert.Equal(w.BoulderId, finished.Session.Project!.BoulderId);
        Assert.Null(finished.Session.ClosesAt);
        Assert.NotNull(finished.Activity);
    }

    [Fact]
    public async Task AGuest_ChangesNothing()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var member = await w.Harness.AddMemberAsync("guest@test", WallRole.Member);
        w.Harness.ActingUser = member;
        var session = await w.StartAsync();
        await using (var db = w.Harness.CreateContext())
        {
            (await db.WallMembers.SingleAsync(m => m.UserId == member.Id)).Role = WallRole.Guest;
            await db.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<GuestReadOnlyException>(() => w.Sessions.SetProjectAsync(session.Id, w.BoulderId));
        await Assert.ThrowsAsync<GuestReadOnlyException>(() => w.Sessions.KeepSessionAsync(session.Id));
    }

    [Fact]
    public async Task StillClimbing_CountsInactivityFromNow()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var session = await w.StartAsync();

        // 18:00: four quiet hours would be 22:00, but the day has to pass too.
        Assert.Equal(SessionHistoryWorld.Evening.AddHours(6), session.ClosesAt);

        w.Clock.Advance(TimeSpan.FromHours(5));
        var kept = await w.Sessions.KeepSessionAsync(session.Id);
        Assert.Equal(SessionHistoryWorld.Evening.AddHours(9), kept.Session!.ClosesAt);

        w.Clock.Advance(TimeSpan.FromHours(3));
        Assert.NotNull(await w.Sessions.GetActiveSessionAsync());
        w.Clock.Advance(TimeSpan.FromHours(2));
        Assert.Null(await w.Sessions.GetActiveSessionAsync());
        Assert.Equal(SessionHistoryWorld.Evening.AddHours(5), (await w.SessionAsync(session.Id)).EndedAt);
    }

    [Fact]
    public async Task StillClimbing_OnASessionAlreadyTimedOut_IsA409_AndClosesIt()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var session = await w.StartAsync();
        w.Clock.Advance(TimeSpan.FromHours(7));

        Assert.IsType<ConflictObjectResult>(await w.EditController(w.Harness.Owner).Keep(session.Id));
        Assert.True((await w.SessionAsync(session.Id)).AutoClosed);
    }

    private static SessionProjectRequest Wants(Guid? boulderId) => new() { BoulderId = boulderId };

    private static SessionResponse Session(IActionResult result) =>
        Assert.IsType<SessionResponse>(Assert.IsType<OkObjectResult>(result).Value);

    private static async Task<Guid> AddBoulderAsync(SessionHistoryWorld w, Guid wallId, bool archived = false)
    {
        await using var db = w.Harness.CreateContext();
        var boulder = new Boulder { WallId = wallId, Name = "Second", CreatedByUserId = w.Harness.Owner.Id, IsArchived = archived };
        db.Boulders.Add(boulder);
        await db.SaveChangesAsync();
        return boulder.Id;
    }
}
