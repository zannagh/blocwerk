// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Smaller things of deleting a gym: the typed name, what a climber still reads, the walls that leave, and no way back.</summary>
public sealed class GymRemovalLeftoverTests
{
    [Fact]
    public async Task AnotherName_DeletesNothing()
    {
        using var h = new WallTestHarness();
        var w = await RemovedGymWorld.CreateAsync(h);
        var service = GymKit.ServiceAs(h, w.Admin);
        await service.SetHiddenAsync(w.Gym.GymId, true);

        var refusal = await Assert.ThrowsAsync<UserFacingException>(() => service.DeleteAsync(w.Gym.GymId, "Blockhalle"));

        Assert.Equal(GymService.NameMismatchMessage, refusal.Message);
        await using var db = h.CreateContext();
        Assert.True(await db.Gyms.AnyAsync(g => g.Id == w.Gym.GymId));
    }

    [Theory]
    [InlineData(false, "Blockhaus", "Level 5")]
    [InlineData(true, null, null)]
    public async Task TheClimbersSessionAndLog_KeepTheGymsAndTheLevelsName_UnlessTheNamesGo(bool removeNames, string? gymName, string? level)
    {
        using var h = new WallTestHarness();
        var w = await RemovedGymWorld.CreateAsync(h);
        await using (var db = h.CreateContext())
        {
            var table = new GymGradeLevel { GymId = w.Gym.GymId, Position = 1, Name = "5", From = "6A", To = "6C", CountsAs = "6B" };
            db.GymGradeLevels.Add(table);
            (await db.Gyms.SingleAsync(g => g.Id == w.Gym.GymId)).UsesGradeLevels = true;
            (await db.Boulders.SingleAsync(b => b.Id == w.Gym.BoulderId)).GradeLevelId = table.Id;
            db.ClimbingSessions.Add(new ClimbingSession { UserId = w.Climber.Id, GymId = w.Gym.GymId, StartedAt = DateTimeOffset.UtcNow.AddMinutes(-5) });
            await db.SaveChangesAsync();
        }

        await w.RemoveAsync(h, removeNames);

        var session = await GymKit.SessionsAs(h, w.Climber).GetActiveSessionAsync();
        Assert.Equal(gymName, session!.GymName);
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(w.Climber);
        var progression = new ProgressionService(h.DbContextFactory, current, Substitute.For<IWallService>(), NullLogger<ProgressionService>.Instance);
        var activity = await progression.GetActivityAsync(w.ActivityId);
        Assert.Equal(level, Assert.Single(activity!.Boulders, b => b.Grade == "6B+").Level);
    }

    [Fact]
    public async Task AWallThatLeaves_LosesItsVisitorsAndShareLink()
    {
        using var h = new WallTestHarness();
        var w = await RemovedGymWorld.CreateAsync(h);
        await using (var db = h.CreateContext())
        {
            (await db.Walls.IgnoreQueryFilters().SingleAsync(x => x.Id == w.WallId)).ShareToken = "shared";
            db.WallVisitLinks.Add(new WallVisitLink
            {
                WallId = w.WallId, CreatedByUserId = w.Climber.Id, TokenHash = "hash", CreatedAt = DateTimeOffset.UtcNow, ExpiresAt = DateTimeOffset.UtcNow.AddDays(1),
            });
            await db.SaveChangesAsync();
        }

        await w.RemoveAsync(h);

        await using var after = h.CreateContext();
        Assert.False(await after.WallVisitLinks.IgnoreQueryFilters().AnyAsync());
        Assert.Null((await after.Walls.IgnoreQueryFilters().SingleAsync(x => x.Id == w.WallId)).ShareToken);
    }

    [Fact]
    public async Task ATakenDownBoulderOfADeletedGym_IsBroughtBackByNobody()
    {
        using var h = new WallTestHarness();
        var w = await RemovedGymWorld.CreateAsync(h);
        await using (var db = h.CreateContext())
        {
            var boulder = await db.Boulders.SingleAsync(b => b.Id == w.Gym.BoulderId);
            (boulder.IsArchived, boulder.TakenDown) = (true, BoulderTakeDown.ByAppAdmin);
            await db.SaveChangesAsync();
        }

        await w.RemoveAsync(h);
        var before = await RemovedGymRows.ReadAsync(h);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => SectionBoulderServiceTests.BouldersAs(h, w.Admin).BringBackAsync(w.Gym.BoulderId));

        Assert.Equal(before, await RemovedGymRows.ReadAsync(h));
    }
}
