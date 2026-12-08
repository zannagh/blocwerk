// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>A rating cleared here stays cleared, saves over a Health write keep both, merges keep one workout once.</summary>
public sealed class HealthFollowUpTests
{
    private static readonly DateTimeOffset Start = SessionHistoryWorld.Evening;
    private static readonly DateTimeOffset End = SessionHistoryWorld.Evening + TimeSpan.FromMinutes(90);

    [Fact]
    public async Task ARatingClearedHere_DoesNotComeBackWithTheNextSync()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var id = await w.ClimbAsync();
        await w.Health().SetOptInAsync(true);
        await w.SendAsync(id, Start, End, effort: 7);

        await w.Progression.UpdateActivityEffortAsync(id, null);

        Assert.IsType<NoContentResult>(await w.SendAsync(id, Start, End, effort: 7));
        Assert.IsType<NoContentResult>(await w.SendAsync(id, Start, End.AddMinutes(5), effort: 7));
        var stored = await w.ActivityAsync(id);
        Assert.Equal((End.AddMinutes(5), null), (stored.HealthEnd, stored.Effort));
        Assert.Null((await w.DetailAsync(id)).EffortSource);
        var synced = Assert.Single(Assert.IsType<HealthSyncResponse>(
            Assert.IsType<OkObjectResult>(await w.Phone().Sync(Start.AddDays(-1))).Value).Activities);
        Assert.Equal((null, null), (synced.Effort, synced.EffortSource));
    }

    [Fact]
    public async Task ASaveThatReadBeforeAHealthWrite_LandsOnTopOfIt()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var id = await w.ClimbAsync();
        await w.Health().SetOptInAsync(true);
        await using var db = w.Harness.CreateContext();
        var stale = await db.Activities.SingleAsync(a => a.Id == id);

        await w.SendAsync(id, Start, End, effort: 7);
        var afterHealth = (await w.ActivityAsync(id)).Revision;
        stale.Effort = 3;
        stale.EffortSource = ActivityEffortSource.User;
        await db.SaveChangesAsync();

        var stored = await w.ActivityAsync(id);
        Assert.Equal((End, 3, ActivityEffortSource.User), (stored.HealthEnd, stored.Effort, stored.EffortSource));
        Assert.Equal(afterHealth + 1, stored.Revision);
    }

    [Fact]
    public async Task ASendWithAnOldRevision_IsRefusedAsStale_WithAMessageThatSaysWhatToDo()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var id = await w.ClimbAsync();
        await w.Health().SetOptInAsync(true);
        var old = (await w.ActivityAsync(id)).Revision;
        await w.Progression.UpdateActivityEffortAsync(id, 4);

        var result = await w.Phone().SetTime(id, new HealthTimeRequest { Revision = old, Start = Start, End = End });

        var refusal = Assert.IsType<HealthRefusalResponse>(Assert.IsType<ConflictObjectResult>(result).Value);
        Assert.Equal("stale", refusal.Reason);
        Assert.Contains("read it again", refusal.Message);
        Assert.Null((await w.ActivityAsync(id)).HealthStart);
    }

    [Fact]
    public async Task Merging_DropsTheSourcesHealthTimes_WhereTheTargetHasTheSameWorkout()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var id = await w.ClimbAsync();
        await w.Health().SetOptInAsync(true);
        await w.SendAsync(id, Start, End, effort: 7);
        var survivor = await MeProfileControllerTests.AddUserAsync(w.Harness, "survivor@test");
        await w.Health(survivor).SetOptInAsync(true);
        var theirs = await AddHealthActivityAsync(w, survivor, Start.AddMinutes(30), End.AddMinutes(30));

        await new AccountMergeService(w.Harness.DbContextFactory, NullLogger<AccountMergeService>.Instance)
            .MergeUsersAsync(w.Harness.Owner.Id, survivor.Id);

        var moved = await w.ActivityAsync(id);
        Assert.Equal((survivor.Id, null, null, null), (moved.UserId, moved.HealthStart, moved.Effort, moved.EffortSource));
        Assert.Equal((End.AddMinutes(30), 6), ((await w.ActivityAsync(theirs)).HealthEnd, (await w.ActivityAsync(theirs)).Effort));
    }

    internal static async Task<Guid> AddHealthActivityAsync(SessionHistoryWorld w, User user, DateTimeOffset start, DateTimeOffset end)
    {
        await using var db = w.Harness.CreateContext();
        var activity = new Activity
        {
            UserId = user.Id,
            StartedAt = start,
            LastEventAt = end,
            HealthStart = start,
            HealthEnd = end,
            Effort = 6,
            EffortSource = ActivityEffortSource.Health,
        };
        db.Activities.Add(activity);
        await db.SaveChangesAsync();
        return activity.Id;
    }
}
