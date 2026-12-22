// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>Health writes beside each other, beside ratings typed on the web, and beside an account merge.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresHealthConcurrencyTests
{
    private static readonly DateTimeOffset Start = SessionHistoryWorld.Evening;

    [PostgresFact]
    public async Task TwoPhonesSendingAgainstOneRevision_SaveOne_AndTheOtherIsToldItIsStale()
    {
        using var w = await SessionHistoryWorld.CreateAsync(PostgresTestDatabase.Create());
        var id = await w.ClimbAsync();
        await w.Health().SetOptInAsync(true);

        for (var round = 0; round < 10; round++)
        {
            var revision = (await w.ActivityAsync(id)).Revision;
            var results = await Task.WhenAll(
                w.Phone().SetTime(id, new HealthTimeRequest { Revision = revision, Start = Start, End = Start.AddMinutes(60 + (2 * round)) }),
                w.Phone().SetTime(id, new HealthTimeRequest { Revision = revision, Start = Start, End = Start.AddMinutes(61 + (2 * round)) }));

            Assert.Single(results, r => r is NoContentResult);
            Assert.Equal("stale", HealthWorld.Reason(Assert.Single(results, r => r is ConflictObjectResult)));
            Assert.Equal(revision + 1, (await w.ActivityAsync(id)).Revision);
        }
    }

    [PostgresFact]
    public async Task RatingsTypedBesideHealthWrites_AllLand_AndEveryChangeCountsTheRevisionUp()
    {
        using var w = await SessionHistoryWorld.CreateAsync(PostgresTestDatabase.Create());
        var id = await w.ClimbAsync();
        await w.Health().SetOptInAsync(true);
        var before = (await w.ActivityAsync(id)).Revision;
        var saved = 0;

        for (var round = 0; round < 15; round++)
        {
            var send = w.SendAsync(id, Start, Start.AddMinutes(60 + round), effort: 5);
            var rate = w.Progression.UpdateActivityEffortAsync(id, 1 + (round % 2));
            await Task.WhenAll(send, rate);
            saved += send.Result is NoContentResult ? 1 : 0;
        }

        var stored = await w.ActivityAsync(id);
        Assert.Equal(1, stored.Effort);
        Assert.Equal(before + 15 + saved, stored.Revision);
    }

    [PostgresFact]
    public async Task AMergeBesideASend_LeavesNoHealthDataWithAnAccountThatDidNotOptIn()
    {
        using var w = await SessionHistoryWorld.CreateAsync(PostgresTestDatabase.Create());
        var merges = new AccountMergeService(w.Harness.DbContextFactory, NullLogger<AccountMergeService>.Instance);
        w.After(TimeSpan.FromHours(2));

        for (var round = 0; round < 10; round++)
        {
            var source = await MeProfileControllerTests.AddUserAsync(w.Harness, $"source{round}@test");
            await w.Health(source).SetOptInAsync(true);
            var id = await HealthFollowUpTests.AddHealthActivityAsync(w, source, Start, Start.AddMinutes(30));

            var send = SendIgnoringTheMergeAsync(w, id, source);
            var merge = merges.MergeUsersAsync(source.Id, w.Harness.Owner.Id);
            await Task.WhenAll(send, merge);

            var moved = await w.ActivityAsync(id);
            Assert.Equal((w.Harness.Owner.Id, null, null), (moved.UserId, moved.HealthStart, moved.Effort));
        }

        await using var db = w.Harness.CreateContext();
        Assert.False(await db.Activities.AnyAsync(a => a.HealthStart != null || a.Effort != null));
    }

    /// <summary>The one order the race above only now and then runs in: the merge is through before the phone's request starts.</summary>
    [PostgresFact]
    public async Task ASendAfterTheMerge_IsRefusedAsNobodys_AndStoresNothing()
    {
        using var w = await SessionHistoryWorld.CreateAsync(PostgresTestDatabase.Create());
        w.After(TimeSpan.FromHours(2));
        var source = await MeProfileControllerTests.AddUserAsync(w.Harness, "source@test");
        await w.Health(source).SetOptInAsync(true);
        var id = await HealthFollowUpTests.AddHealthActivityAsync(w, source, Start, Start.AddMinutes(30));
        await new AccountMergeService(w.Harness.DbContextFactory, NullLogger<AccountMergeService>.Instance)
            .MergeUsersAsync(source.Id, w.Harness.Owner.Id);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => w.SendAsync(id, Start, Start.AddMinutes(45), effort: 8, user: source));

        var moved = await w.ActivityAsync(id);
        Assert.Equal((w.Harness.Owner.Id, null, null), (moved.UserId, moved.HealthStart, moved.Effort));
    }

    // A send that waited for the merge finds no activity of its own; one that starts after it finds no account and is
    // refused. Only what is stored afterwards matters.
    private static async Task SendIgnoringTheMergeAsync(SessionHistoryWorld w, Guid id, Entities.User source)
    {
        try
        {
            await w.SendAsync(id, Start, Start.AddMinutes(45), effort: 8, user: source);
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
