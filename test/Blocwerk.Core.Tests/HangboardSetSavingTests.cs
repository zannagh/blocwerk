// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.HangboardSetKit;

namespace Blocwerk.Core.Tests;

/// <summary>Each hangboard set is saved as it is stopped: one row per training, no set lost and none counted twice.</summary>
public sealed class HangboardSetSavingTests
{
    [Fact]
    public async Task SetsOfOneSession_AddUpInOneRow_AndMoveItsActivityOn()
    {
        using var h = await HarnessAsync();
        var key = Guid.NewGuid();
        var first = await Service(h).AddHangboardSetAsync(Set(key, 10, Noon));
        await Service(h).AddHangboardSetAsync(Set(key, 12.5, Noon.AddMinutes(20), first, edge: 15));

        var row = Assert.Single(await RowsAsync(h));
        Assert.Equal((key, 2, TimeSpan.FromSeconds(22.5), 15), (row.ClientRequestId, row.Sets, row.Duration, row.EdgeSizeMm));
        var activity = Assert.Single(await ActivitiesAsync(h));
        Assert.Equal((row.ActivityId, Noon, Noon.AddMinutes(20)), (activity.Id, activity.StartedAt, activity.LastEventAt));
    }

    [Fact]
    public async Task ASetSentAgainAfterALostAnswer_CountsOnce()
    {
        using var h = await HarnessAsync();
        var first = Set(Guid.NewGuid(), 10.1234567, Noon);
        var saved = await Service(h).AddHangboardSetAsync(first);
        await Service(h).AddHangboardSetAsync(first);
        var second = Set(first.Key, 7, Noon.AddMinutes(1), saved);
        await Service(h).AddHangboardSetAsync(second);
        await Service(h).AddHangboardSetAsync(second);

        Assert.Equal(2, Assert.Single(await RowsAsync(h)).Sets);
    }

    /// <summary>Three sets where this page expected three, but the third is the other tab's: the summed time tells.</summary>
    [Fact]
    public async Task ASetOfAnotherTab_IsNotTakenForTheOneWhoseAnswerWasLost()
    {
        using var h = await HarnessAsync();
        var key = Guid.NewGuid();
        var before = await Service(h).AddHangboardSetAsync(Set(key, 10, Noon));
        await Service(h).AddHangboardSetAsync(Set(key, 8, Noon.AddMinutes(1), before));
        await Service(h).AddHangboardSetAsync(Set(key, 9, Noon.AddMinutes(2), before));

        var row = Assert.Single(await RowsAsync(h));
        Assert.Equal((3, TimeSpan.FromSeconds(27)), (row.Sets, row.Duration));
    }

    [Fact]
    public async Task TwoTabsWithTheirOwnKeys_AreTwoRowsInOneActivity()
    {
        using var h = await HarnessAsync();
        await Service(h).AddHangboardSetAsync(Set(Guid.NewGuid(), 10, Noon));
        await Service(h).AddHangboardSetAsync(Set(Guid.NewGuid(), 10, Noon.AddMinutes(1)));

        Assert.Equal(2, (await RowsAsync(h)).Count);
        Assert.Single(await ActivitiesAsync(h));
    }

    [Fact]
    public async Task AnotherPersonsKey_FindsNothing_AndTouchesNothing()
    {
        using var h = await HarnessAsync();
        var key = Guid.NewGuid();
        var mine = await Service(h).AddHangboardSetAsync(Set(key, 10, Noon));

        h.ActingUser = await h.AddMemberAsync("member@test", WallRole.Member);
        Assert.Null(await Service(h).FindHangboardSessionToContinueAsync(key, Noon));
        Assert.False(await Service(h).SetHangboardLoadAsync(key, 6, 50));
        await Service(h).DiscardHangboardSessionsAsync([key]);
        var theirs = await Service(h).AddHangboardSetAsync(Set(key, 5, Noon));

        Assert.NotEqual(mine.Id, theirs.Id);
        var kept = Assert.Single(await RowsAsync(h), r => r.Id == mine.Id);
        Assert.Equal((1, 20), (kept.Sets, kept.EdgeSizeMm));
    }

    /// <summary>The person's midnight, not UTC's: 22:30 and 23:30 UTC are two days in Berlin in winter.</summary>
    [Theory]
    [InlineData(22.5, 23.5, true)]
    [InlineData(21, 22.9, false)]
    [InlineData(8, 11.9, false)]
    [InlineData(8, 12.1, true)]
    public async Task OnAnotherDayOrAfterFourHours_ASetStartsANewRowAndActivity(double firstHour, double secondHour, bool anew)
    {
        using var h = await HarnessAsync("Europe/Berlin");
        var day = Noon.AddHours(-12);
        var key = Guid.NewGuid();
        var first = await Service(h).AddHangboardSetAsync(Set(key, 10, day.AddHours(firstHour)));
        var later = Set(key, 11, day.AddHours(secondHour), first);

        Assert.Equal(anew, await Service(h).FindHangboardSessionToContinueAsync(key, later.At) is null);
        var second = await Service(h).AddHangboardSetAsync(later);
        await Service(h).AddHangboardSetAsync(later);

        Assert.Equal(anew ? later.FreshKey : key, second.ClientRequestId);
        Assert.Equal(anew ? [1, 1] : [2], (await RowsAsync(h)).Select(r => r.Sets));
        Assert.Equal(anew ? 2 : 1, (await ActivitiesAsync(h)).Count);
    }

    /// <summary>The four hours count from the last thing logged in the training, a climb too, not from the last set.</summary>
    [Fact]
    public async Task AClimbInBetween_KeepsTheSessionOpen()
    {
        using var h = await HarnessAsync();
        var key = Guid.NewGuid();
        var first = await Service(h).AddHangboardSetAsync(Set(key, 10, Noon));
        await using (var db = h.CreateContext())
        {
            (await db.Activities.SingleAsync()).LastEventAt = Noon.AddHours(3);
            await db.SaveChangesAsync();
        }

        await Service(h).AddHangboardSetAsync(Set(key, 10, Noon.AddHours(6), first));

        Assert.Equal(2, Assert.Single(await RowsAsync(h)).Sets);
    }

    [Fact]
    public async Task ARowDeletedElsewhere_TheNextSetStartsANewOne()
    {
        using var h = await HarnessAsync();
        var first = await Service(h).AddHangboardSetAsync(Set(Guid.NewGuid(), 10, Noon));
        await Service(h).DeleteHangboardSessionAsync(first.Id);

        var next = Set(first.ClientRequestId!.Value, 11, Noon.AddMinutes(1), first);
        await Service(h).AddHangboardSetAsync(next);
        await Service(h).AddHangboardSetAsync(next);

        var row = Assert.Single(await RowsAsync(h));
        Assert.Equal((next.FreshKey, 1), (row.ClientRequestId, row.Sets));
    }

    [Fact]
    public async Task Discarding_LeavesNoEmptyActivity_AndASecondTimeIsNoError()
    {
        using var h = await HarnessAsync();
        var key = Guid.NewGuid();
        await Service(h).AddHangboardSetAsync(Set(key, 10, Noon));

        await Service(h).DiscardHangboardSessionsAsync([key]);
        await Service(h).DiscardHangboardSessionsAsync([key]);

        Assert.Empty(await RowsAsync(h));
        Assert.Empty(await ActivitiesAsync(h));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Deleting_KeepsAnActivityThatIsRatedOrHoldsMore(bool rated)
    {
        using var h = await HarnessAsync();
        var session = await Service(h).AddHangboardSetAsync(Set(Guid.NewGuid(), 10, Noon));
        if (!rated)
        {
            await Service(h).AddHangboardSetAsync(Set(Guid.NewGuid(), 10, Noon.AddMinutes(1)));
        }

        await using (var db = h.CreateContext())
        {
            (await db.Activities.SingleAsync()).Effort = rated ? 6 : null;
            await db.SaveChangesAsync();
        }

        await Service(h).DeleteHangboardSessionAsync(session.Id);

        Assert.Single(await ActivitiesAsync(h));
    }

    [Fact]
    public async Task TheEmptyKey_IsRefused()
    {
        using var h = await HarnessAsync();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Service(h).AddHangboardSetAsync(Set(Guid.Empty, 10, Noon)));
    }

    private static async Task<WallTestHarness> HarnessAsync(string? zone = null)
    {
        var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await using var db = h.CreateContext();
        (await db.Users.SingleAsync(u => u.Id == h.Owner.Id)).TimeZoneId = zone;
        await db.SaveChangesAsync();
        return h;
    }
}
