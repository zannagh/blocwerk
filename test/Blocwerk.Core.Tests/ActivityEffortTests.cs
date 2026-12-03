// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>The effort rating of an activity: 1 to 10 or none, set by its owner only.</summary>
public sealed class ActivityEffortTests
{
    [Fact]
    public async Task ARating_IsSaved_Listed_AndCleared()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var id = await AddActivityAsync(h, h.Owner.Id);
        var controller = Controller(h, h.Owner);

        var rated = Assert.IsType<ActivityDetailResponse>(
            Assert.IsType<OkObjectResult>(await controller.SetEffort(id, new ActivityEffortRequest { Effort = 7 })).Value);
        Assert.Equal((7, "User"), (rated.Effort, rated.EffortSource));
        var listed = Assert.Single(await Progression(h, h.Owner).GetActivitiesAsync());
        Assert.Equal((7, ActivityEffortSource.User), (listed.Effort, listed.EffortSource));

        var cleared = Assert.IsType<ActivityDetailResponse>(
            Assert.IsType<OkObjectResult>(await controller.SetEffort(id, new ActivityEffortRequest { Effort = null })).Value);
        Assert.Null(cleared.Effort);
        Assert.Null(cleared.EffortSource);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    [InlineData(-1)]
    public async Task ARatingOutsideTheScale_IsRefused(int effort)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var id = await AddActivityAsync(h, h.Owner.Id);

        Assert.IsType<BadRequestObjectResult>(await Controller(h, h.Owner).SetEffort(id, new ActivityEffortRequest { Effort = effort }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Progression(h, h.Owner).UpdateActivityEffortAsync(id, effort));
        Assert.Null((await ReadAsync(h, id)).Effort);
    }

    [Fact]
    public async Task SomeoneElsesActivity_IsA404_AndUntouched()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var other = await MeProfileControllerTests.AddUserAsync(h, "other@test");
        var theirs = await AddActivityAsync(h, other.Id);

        Assert.IsType<NotFoundObjectResult>(await Controller(h, h.Owner).SetEffort(theirs, new ActivityEffortRequest { Effort = 5 }));
        Assert.Null((await ReadAsync(h, theirs)).Effort);
    }

    [Fact]
    public void ABodyWithoutTheField_DoesNotClearTheRating()
    {
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ActivityEffortRequest>("{}", web));
        Assert.Null(JsonSerializer.Deserialize<ActivityEffortRequest>("{\"effort\":null}", web)!.Effort);
    }

    [Fact]
    public async Task MergingAccounts_KeepsTheRatingOnTheSurvivor()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var source = await MeProfileControllerTests.AddUserAsync(h, "old@test");
        var id = await AddActivityAsync(h, source.Id);
        await Progression(h, source).UpdateActivityEffortAsync(id, 9);

        await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance)
            .MergeUsersAsync(source.Id, h.Owner.Id);

        var kept = await ReadAsync(h, id);
        Assert.Equal((h.Owner.Id, 9, ActivityEffortSource.User), (kept.UserId, kept.Effort, kept.EffortSource));
    }

    [Theory]
    [InlineData(1, "Easy")]
    [InlineData(3, "Easy")]
    [InlineData(4, "Moderate")]
    [InlineData(6, "Moderate")]
    [InlineData(7, "Hard")]
    [InlineData(8, "Hard")]
    [InlineData(9, "All Out")]
    [InlineData(10, "All Out")]
    public void TheScale_NamesItsBands(int effort, string word) => Assert.Equal(word, EffortScale.Word(effort));

    private static async Task<Guid> AddActivityAsync(WallTestHarness h, Guid userId)
    {
        await using var db = h.CreateContext();
        var activity = new Activity { UserId = userId, StartedAt = DateTimeOffset.UtcNow.AddHours(-2), LastEventAt = DateTimeOffset.UtcNow.AddHours(-1) };
        db.Activities.Add(activity);
        await db.SaveChangesAsync();
        return activity.Id;
    }

    private static async Task<Activity> ReadAsync(WallTestHarness h, Guid id)
    {
        await using var db = h.CreateContext();
        return await db.Activities.AsNoTracking().SingleAsync(a => a.Id == id);
    }

    private static ProgressionService Progression(WallTestHarness h, User user) =>
        new(h.DbContextFactory, MeProfileControllerTests.RealCurrentUser(h, user), h.WallService, NullLogger<ProgressionService>.Instance);

    private static MeActivityController Controller(WallTestHarness h, User user) => new(Progression(h, user))
    {
        ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
    };
}
