// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary><c>/api/v1/gyms/{g}/sections</c> for the companion app: what a climber reads there, and what they are refused.</summary>
public sealed class DeviceGymSectionsControllerTests
{
    private static readonly DateOnly Day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-3);

    [Fact]
    public async Task TheSections_StandByName_WithTheirCount_LatestDay_AndColours()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await SectionKit.SectionsAs(h, w.Moderator).AddAsync(w.GymId, "Arch");
        var team = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);
        await team.AddAsync(w.SectionId, new SectionBoulderInput("6A", "red", SetOn: Day.AddDays(-1)));
        await team.AddAsync(w.SectionId, new SectionBoulderInput("6B", "blue", SetOn: Day));

        var sections = Ok<IEnumerable<DeviceGymSection>>(await As(h, await GymKit.AccountAsync(h, "climber")).List(w.GymId, default)).ToList();

        Assert.Equal([("Arch", 0, null), ("Cave", 3, Day)], sections.Select(s => (s.Name, s.BoulderCount, s.LastSet)));
        Assert.Empty(sections[0].HoldColors);
        Assert.Equal(SectionColors.Keys.Where(k => k is "red" or "blue"), sections[1].HoldColors);
        Assert.Equal(w.SectionId, sections[1].Id);
    }

    [Fact]
    public async Task ASectionsBoulders_TellTheCallersOwnBest_AndNobodyElses_NorWhoAddedThem()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var added = await SectionBoulderServiceTests.BouldersAs(h, w.Moderator)
            .AddAsync(w.SectionId, new SectionBoulderInput("V3", "red", "Dach", Day, "no arete"));
        var (sam, other) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "other"));
        await LoggedAsync(h, sam, added.Id, AttemptType.Attempt, AttemptType.Send);

        var mine = Ok<DeviceSectionBoulders>(await As(h, sam).Boulders(w.GymId, w.SectionId));

        Assert.Equal((w.SectionId, "Cave", false, false), (mine.Id, mine.Name, mine.IsClosed, mine.HasArchive));
        Assert.Equal([added.Id, w.BoulderId], mine.Boulders.Select(b => b.Id));
        Assert.Equal(new DeviceSectionBoulder(added.Id, "Dach", "6A+", "red", Day, "no arete", false, "Send"), mine.Boulders[0] with { Tags = null });
        Assert.Null(mine.Boulders[1].MyBest);

        var others = Ok<DeviceSectionBoulders>(await As(h, other).Boulders(w.GymId, w.SectionId));
        Assert.All(others.Boulders, b => Assert.Null(b.MyBest));
        var json = JsonSerializer.Serialize(others, JsonSerializerOptions.Web);
        Assert.DoesNotContain("moderator", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(w.Moderator.Id.ToString(), json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"\"setOn\":\"{Day:yyyy-MM-dd}\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhatStoodThereBefore_IsAnsweredOnlyWhenAskedFor()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var team = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);
        var gone = await team.AddAsync(w.SectionId, new SectionBoulderInput("6A", "red"));
        await team.ArchiveAsync(gone.Id);
        var climber = As(h, await GymKit.AccountAsync(h, "climber"));

        var now = Ok<DeviceSectionBoulders>(await climber.Boulders(w.GymId, w.SectionId));
        Assert.True(now.HasArchive);
        Assert.Equal([w.BoulderId], now.Boulders.Select(b => b.Id));
        var before = Ok<DeviceSectionBoulders>(await climber.Boulders(w.GymId, w.SectionId, archived: true));
        Assert.Equal([gone.Id], before.Boulders.Select(b => b.Id));
    }

    [Fact]
    public async Task ABoulderThatWasTakenDown_IsAnsweredToTheGymsPeopleOnly_AndCountedForThemOnly()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == w.BoulderId)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.TakenDown, BoulderTakeDown.ByGym));
        }

        var climber = As(h, await GymKit.AccountAsync(h, "climber"));
        Assert.Empty(Ok<DeviceSectionBoulders>(await climber.Boulders(w.GymId, w.SectionId)).Boulders);
        Assert.Equal(0, Ok<IEnumerable<DeviceGymSection>>(await climber.List(w.GymId, default)).Single().BoulderCount);

        var owner = As(h, w.Owner);
        Assert.True(Assert.Single(Ok<DeviceSectionBoulders>(await owner.Boulders(w.GymId, w.SectionId)).Boulders).IsTakenDown);
        Assert.Equal(1, Ok<IEnumerable<DeviceGymSection>>(await owner.List(w.GymId, default)).Single().BoulderCount);
    }

    [Fact]
    public async Task AClosedSection_LeavesTheList_AndIsForTheGymsTeam()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(s => s.Id == w.SectionId).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, false));
        }

        var climber = As(h, await GymKit.AccountAsync(h, "climber"));
        Assert.Empty(Ok<IEnumerable<DeviceGymSection>>(await climber.List(w.GymId, default)));
        Refused(await climber.Boulders(w.GymId, w.SectionId), DeviceGymSectionsController.NotFoundMessage);
        var closed = Ok<DeviceSectionBoulders>(await As(h, w.Moderator).Boulders(w.GymId, w.SectionId));
        Assert.True(closed.IsClosed);
        Assert.Single(closed.Boulders);
    }

    [Fact]
    public async Task AHiddenGym_IsA404ForEverybodyButItsPeople()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await GymKit.HideAsync(h, w.GymId);

        foreach (var who in new[] { await GymKit.AccountAsync(h, "climber"), await GymKit.AccountAsync(h, "root", appAdmin: true) })
        {
            Refused(await As(h, who).List(w.GymId, default), GymService.NotFoundMessage);
            Refused(await As(h, who).Boulders(w.GymId, w.SectionId), DeviceGymSectionsController.NotFoundMessage);
        }

        Assert.Single(Ok<IEnumerable<DeviceGymSection>>(await As(h, w.Moderator).List(w.GymId, default)));
        Assert.Single(Ok<DeviceSectionBoulders>(await As(h, w.Moderator).Boulders(w.GymId, w.SectionId)).Boulders);
    }

    [Fact]
    public async Task AnUnknownOne_AnotherGyms_AndAWall_AreA404()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var w = await SectionKit.WorldAsync(h);
        var (otherGym, otherOwner) = await GymKit.GymAsync(h, "Another gym");
        await GymKit.PutWallIntoAsync(h, w.GymId);

        Refused(await As(h, w.Owner).List(Guid.NewGuid(), default), GymService.NotFoundMessage);
        Refused(await As(h, w.Owner).Boulders(w.GymId, Guid.NewGuid()), DeviceGymSectionsController.NotFoundMessage);
        Refused(await As(h, otherOwner).Boulders(otherGym, w.SectionId), DeviceGymSectionsController.NotFoundMessage);
        Refused(await As(h, h.Owner).Boulders(w.GymId, h.WallId), DeviceGymSectionsController.NotFoundMessage);
        Assert.Empty(Ok<IEnumerable<DeviceGymSection>>(await As(h, otherOwner).List(otherGym, default)));
    }

    [Fact]
    public async Task ASuspendedAccount_ReadsNoBoulders()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var suspended = As(h, await GymKit.AccountAsync(h, "suspended", suspended: true));

        Assert.Empty(Ok<IEnumerable<DeviceGymSection>>(await suspended.List(w.GymId, default)));
        Refused(await suspended.Boulders(w.GymId, w.SectionId), DeviceGymSectionsController.NotFoundMessage);
    }

    [Fact]
    public async Task AClimberWhoIsNoMember_ReadsASectionsDisputes_WithoutThoseOfWhatWasTakenDown()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var takenDown = await SectionKit.BoulderAsync(h, w);
        await DisputeAsync(h, w.BoulderId);
        await DisputeAsync(h, takenDown);
        await using (var db = h.CreateContext())
        {
            await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == takenDown)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.TakenDown, BoulderTakeDown.ByGym));
        }

        var climber = As(h, await GymKit.AccountAsync(h, "climber"));

        var found = Ok<DeviceGradeDisputes>(await climber.GradeDisputes(w.GymId, w.SectionId, default));

        Assert.Equal(new DeviceGradeDispute(w.BoulderId, 1, "6C"), Assert.Single(found.Disputes));
        Assert.Equal(2, Ok<DeviceGradeDisputes>(await As(h, w.Moderator).GradeDisputes(w.GymId, w.SectionId, default)).Disputes.Count);
    }

    [Fact]
    public async Task ASectionsDisputes_AreA404_InAHiddenGym_AndUnderAnotherGym()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await DisputeAsync(h, w.BoulderId);
        var (otherGym, otherOwner) = await GymKit.GymAsync(h, "Another gym");
        var climber = await GymKit.AccountAsync(h, "climber");

        Refused(await As(h, otherOwner).GradeDisputes(otherGym, w.SectionId, default), DeviceGymSectionsController.NotFoundMessage);
        Refused(await As(h, climber).GradeDisputes(otherGym, w.SectionId, default), DeviceGymSectionsController.NotFoundMessage);
        await GymKit.HideAsync(h, w.GymId);
        Refused(await As(h, climber).GradeDisputes(w.GymId, w.SectionId, default), DeviceGymSectionsController.NotFoundMessage);
    }

    // Set 6B+, one vote for 7A: it counts as 6C.
    private static async Task DisputeAsync(WallTestHarness h, Guid boulderId)
    {
        var voter = await GymKit.AccountAsync(h, "voter" + boulderId.ToString("N"));
        await using var db = h.CreateContext();
        (await db.Boulders.IgnoreQueryFilters().SingleAsync(b => b.Id == boulderId)).Grade = "6B+";
        db.GradeVotes.Add(new GradeVote { BoulderId = boulderId, UserId = voter.Id, Grade = "7A", Against = "6B+", FromProposal = true });
        await db.SaveChangesAsync();
    }

    private static DeviceGymSectionsController As(WallTestHarness h, User who)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return new(GymKit.ServiceAs(h, who), SectionBoulderServiceTests.BouldersAs(h, who), new GradeDisputeReader(h.DbContextFactory, current));
    }

    private static async Task LoggedAsync(WallTestHarness h, User who, Guid boulderId, params AttemptType[] results)
    {
        await using var db = h.CreateContext();
        db.Attempts.AddRange(results.Select(r => new Attempt { BoulderId = boulderId, UserId = who.Id, Type = r }));
        await db.SaveChangesAsync();
    }

    private static T Ok<T>(IActionResult result) => Assert.IsAssignableFrom<T>(Assert.IsType<OkObjectResult>(result).Value);

    private static void Refused(IActionResult result, string message)
    {
        var refused = Assert.IsType<ObjectResult>(result);
        Assert.Equal((404, message), (refused.StatusCode, Assert.IsType<ApiErrorResponse>(refused.Value).Message));
    }
}
