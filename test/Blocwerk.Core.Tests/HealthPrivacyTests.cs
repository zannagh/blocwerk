// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>Whose Health data it is: own activities only, deleted on opt-out, never moved to someone who did not opt in.</summary>
public sealed class HealthPrivacyTests
{
    private static readonly DateTimeOffset Start = SessionHistoryWorld.Evening;
    private static readonly DateTimeOffset End = SessionHistoryWorld.Evening + TimeSpan.FromMinutes(90);

    [Fact]
    public async Task SomeoneElse_CanNeitherReadNorWriteIt()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var id = await w.ClimbAsync();
        await w.Health().SetOptInAsync(true);
        await w.SendAsync(id, Start, End, effort: 7);
        var other = await MeProfileControllerTests.AddUserAsync(w.Harness, "other@test");
        await w.Health(other).SetOptInAsync(true);

        Assert.IsType<NotFoundObjectResult>(await w.SendAsync(id, Start, End.AddMinutes(5), user: other));
        Assert.IsType<NotFoundObjectResult>(await w.Phone(other).ClearTime(id));
        Assert.Empty((await w.Health(other).GetActivitiesAsync(Start.AddDays(-30))).Activities);
        Assert.Equal(End, (await w.ActivityAsync(id)).HealthEnd);
    }

    [Fact]
    public async Task OptingOut_DeletesWhatCameFromHealth_AndNothingElse()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var first = await w.ClimbAsync();
        w.After(TimeSpan.FromHours(5));
        var secondStart = w.Clock.GetUtcNow();
        var second = await w.ClimbAsync();
        await w.Health().SetOptInAsync(true);
        await w.SendAsync(first, Start, End, effort: 7);
        await w.Progression.UpdateActivityEffortAsync(second, 3);
        await w.SendAsync(second, secondStart, secondStart.AddHours(1), effort: 9);
        await w.Progression.UpdateActivityDurationAsync(second, 30);
        var revision = (await w.ActivityAsync(first)).Revision;

        Assert.Null(await w.Health().SetOptInAsync(false));

        var cleared = await w.ActivityAsync(first);
        Assert.Equal((null, null, null, null), (cleared.HealthStart, cleared.HealthEnd, cleared.Effort, cleared.EffortSource));
        Assert.True(cleared.Revision > revision);
        var kept = await w.ActivityAsync(second);
        Assert.Equal((null, 3, ActivityEffortSource.User, 30), (kept.HealthStart, kept.Effort, kept.EffortSource, kept.DurationMinutes));
        Assert.Equal("notEnabled", HealthWorld.Reason(await w.SendAsync(first, Start, End)));
    }

    [Fact]
    public async Task OptingInAgain_KeepsTheFirstDate()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var since = await w.Health().SetOptInAsync(true);
        w.After(TimeSpan.FromDays(1));

        Assert.Equal(since, await w.Health().SetOptInAsync(true));
    }

    [Fact]
    public async Task AHealthRating_FillsAnEmptyOne_AndGoesWithUndo()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var id = await w.ClimbAsync();
        await w.Health().SetOptInAsync(true);

        await w.SendAsync(id, Start, End, effort: 8);
        var rated = await w.DetailAsync(id);
        Assert.Equal((8, ActivityEffortSource.Health), (rated.Effort, rated.EffortSource));
        await w.Phone().ClearTime(id);
        Assert.Null((await w.DetailAsync(id)).Effort);

        await w.Progression.UpdateActivityEffortAsync(id, 2);
        await w.SendAsync(id, Start, End, effort: 8);
        await w.Phone().ClearTime(id);
        var own = await w.DetailAsync(id);
        Assert.Equal((2, ActivityEffortSource.User), (own.Effort, own.EffortSource));
        Assert.IsType<BadRequestObjectResult>(await w.SendAsync(id, Start, End, effort: 11));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Merging_MovesHealthData_OnlyIntoAnAccountThatOptedIn(bool optedIn)
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var id = await w.ClimbAsync();
        await w.Health().SetOptInAsync(true);
        await w.SendAsync(id, Start, End, effort: 7);
        var survivor = await MeProfileControllerTests.AddUserAsync(w.Harness, "survivor@test");
        if (optedIn)
        {
            await w.Health(survivor).SetOptInAsync(true);
        }

        await new AccountMergeService(w.Harness.DbContextFactory, NullLogger<AccountMergeService>.Instance)
            .MergeUsersAsync(w.Harness.Owner.Id, survivor.Id);

        var moved = await w.ActivityAsync(id);
        Assert.Equal(survivor.Id, moved.UserId);
        Assert.Equal(optedIn ? End : null, moved.HealthEnd);
        Assert.Equal(optedIn ? 7 : null, moved.Effort);
    }

    [Fact]
    public async Task TheSyncList_SaysWhatAPhoneNeeds_FromTheGivenDay()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var old = await w.ClimbAsync();
        w.After(TimeSpan.FromDays(2));
        var from = w.Clock.GetUtcNow();
        var id = await w.ClimbAsync();

        var page = Assert.IsType<HealthSyncResponse>(
            Assert.IsType<OkObjectResult>(await w.Phone().Sync(from.ToOffset(TimeSpan.FromHours(-5)))).Value);

        var only = Assert.Single(page.Activities);
        Assert.NotEqual(old, only.Id);
        Assert.Equal((id, 60, 1, false, "Events"), (only.Id, only.DurationMinutes, only.BoulderCount, only.GymImport, only.TimeSource));
        Assert.True(page.Complete);
        Assert.IsType<BadRequestObjectResult>(await w.Phone().Sync(null));
    }
}
