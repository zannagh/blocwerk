// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>The session rating of an activity: 1 to 5 or none, set by its owner only.</summary>
public sealed class ActivityRatingTests
{
    [Fact]
    public async Task ARating_IsSaved_Listed_AndCleared()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var id = await AddActivityAsync(h, h.Owner.Id);
        var controller = Controller(h, h.Owner);

        var rated = Assert.IsType<ActivityDetailResponse>(
            Assert.IsType<OkObjectResult>(await controller.SetRating(id, new ActivityRatingRequest { Rating = 4 })).Value);
        Assert.Equal(4, rated.SessionRating);
        var listed = Assert.Single(await Progression(h, h.Owner).GetActivitiesAsync());
        Assert.Equal(4, listed.SessionRating);

        var cleared = Assert.IsType<ActivityDetailResponse>(
            Assert.IsType<OkObjectResult>(await controller.SetRating(id, new ActivityRatingRequest { Rating = null })).Value);
        Assert.Null(cleared.SessionRating);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(-1)]
    public async Task ARatingOutsideTheScale_IsRefused(int rating)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var id = await AddActivityAsync(h, h.Owner.Id);

        Assert.IsType<BadRequestObjectResult>(await Controller(h, h.Owner).SetRating(id, new ActivityRatingRequest { Rating = rating }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Progression(h, h.Owner).UpdateActivityRatingAsync(id, rating));
        Assert.Null((await ReadAsync(h, id)).SessionRating);
    }

    [Fact]
    public async Task SomeoneElsesActivity_IsA404_AndUntouched()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var other = await MeProfileControllerTests.AddUserAsync(h, "other@test");
        var theirs = await AddActivityAsync(h, other.Id);

        Assert.IsType<NotFoundObjectResult>(await Controller(h, h.Owner).SetRating(theirs, new ActivityRatingRequest { Rating = 5 }));
        Assert.Null((await ReadAsync(h, theirs)).SessionRating);
    }

    [Fact]
    public void ABodyWithoutTheField_DoesNotClearTheRating()
    {
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ActivityRatingRequest>("{}", web));
        Assert.Null(JsonSerializer.Deserialize<ActivityRatingRequest>("{\"rating\":null}", web)!.Rating);
    }

    [Fact]
    public async Task MergingAccounts_KeepsTheRatingOnTheSurvivor()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var source = await MeProfileControllerTests.AddUserAsync(h, "old@test");
        var id = await AddActivityAsync(h, source.Id);
        await Progression(h, source).UpdateActivityRatingAsync(id, 5);

        await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance)
            .MergeUsersAsync(source.Id, h.Owner.Id);

        var kept = await ReadAsync(h, id);
        Assert.Equal((h.Owner.Id, 5), (kept.UserId, kept.SessionRating));
    }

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
