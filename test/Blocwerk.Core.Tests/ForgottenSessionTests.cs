// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>A forgotten session ends at the last sign of climbing and is no measure of any activity.</summary>
public sealed class ForgottenSessionTests
{
    private static TimeSpan Minutes(int minutes) => TimeSpan.FromMinutes(minutes);

    private static TimeSpan Hours(int hours) => TimeSpan.FromHours(hours);

    [Fact]
    public async Task FoundDaysLater_ItEndsAtTheLastLogOfThatVisit()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var session = await w.StartAsync();
        await w.LogAsync(w.After(Minutes(20)));
        var last = w.After(Minutes(40));
        var activity = await w.LogAsync(last);
        await w.LogAsync(w.After(Hours(48)));

        Assert.Null(await w.Sessions.GetActiveSessionAsync());

        var closed = await w.SessionAsync(session.Id);
        Assert.Equal((last, true, null), (closed.EndedAt, closed.AutoClosed, closed.ActivityId));
        Assert.Equal(40, (await w.DetailAsync(activity)).DurationMinutes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithNothingLogged_ItEndsAtItsStart_AndMakesNoEntry(bool byPressingEnd)
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var session = await w.StartAsync();
        w.Clock.Advance(Hours(30));

        if (byPressingEnd)
        {
            await w.Sessions.EndSessionAsync();
        }
        else
        {
            await w.Sessions.GetActiveSessionAsync();
        }

        var closed = await w.SessionAsync(session.Id);
        Assert.Equal((session.StartedAt, true), (closed.EndedAt, closed.AutoClosed));
        Assert.Empty(await w.ActivitiesAsync());
    }

    [Theory]
    [InlineData(3, false, 1)]
    [InlineData(5, true, 0)]
    public async Task TheNextStart_CountsTheOldSessionOnlyWithinTheGap(int hoursLater, bool forgotten, int entries)
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        w.Clock.Advance(Hours(-9));
        var old = await w.StartAsync();
        w.Clock.Advance(Hours(hoursLater));

        await w.StartAsync();

        Assert.Equal(forgotten, (await w.SessionAsync(old.Id)).AutoClosed);
        Assert.Equal(entries, (await w.ActivitiesAsync()).Count);
    }

    [Fact]
    public async Task EndingPastMidnight_WithRecentClimbing_Counts()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        w.Clock.Advance(Hours(5));
        var session = await w.StartAsync();
        w.Clock.Advance(Minutes(90));

        await w.Sessions.EndSessionAsync();

        Assert.False((await w.SessionAsync(session.Id)).AutoClosed);
        Assert.Equal(90, (await w.DetailAsync(Assert.Single(await w.ActivitiesAsync()).Id)).DurationMinutes);
    }

    [Fact]
    public async Task ReadPastMidnight_ASessionStillBeingClimbed_StaysLive_AndCountsWhenEnded()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        w.Clock.Advance(Hours(5));
        var session = await w.StartAsync();
        await w.LogAsync(w.After(Minutes(30)));
        w.Clock.Advance(Minutes(60));

        Assert.Equal(session.Id, (await w.Sessions.GetActiveSessionAsync())?.Id);

        var late = await w.LogAsync(w.After(Minutes(15)));
        w.Clock.Advance(Minutes(5));
        var finished = await w.Sessions.FinishSessionAsync(session.Id);

        Assert.Equal((false, late), (finished!.AutoClosed, finished.ActivityId));
    }

    [Fact]
    public async Task ReadTheSameDay_AQuietSession_IsClosed()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        w.Clock.Advance(Hours(-10));
        var session = await w.StartAsync();
        var last = w.After(Minutes(30));
        await w.LogAsync(last);
        w.Clock.Advance(Hours(4));
        Assert.NotNull(await w.Sessions.GetActiveSessionAsync());
        w.Clock.Advance(Minutes(1));

        Assert.Null(await w.Sessions.GetActiveSessionAsync());

        var closed = await w.SessionAsync(session.Id);
        Assert.Equal((last, true), (closed.EndedAt, closed.AutoClosed));
    }

    [Fact]
    public async Task ReadPastMidnight_AQuietSession_IsClosed()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        w.Clock.Advance(Hours(5));
        var session = await w.StartAsync();
        var last = w.After(Minutes(30));
        await w.LogAsync(last);
        w.Clock.Advance(Hours(5));

        Assert.Null(await w.Sessions.GetActiveSessionAsync());

        var closed = await w.SessionAsync(session.Id);
        Assert.Equal((last, true), (closed.EndedAt, closed.AutoClosed));
    }

    [Fact]
    public async Task EndedTheSameDayAfterALongQuiet_ItDoesNotCount()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        w.Clock.Advance(Hours(-8));
        var session = await w.StartAsync();
        w.Clock.Advance(Hours(11));

        var finished = await w.Sessions.FinishSessionAsync(session.Id);

        Assert.Equal((session.StartedAt, true, null), (finished!.EndedAt, finished.AutoClosed, finished.ActivityId));
        Assert.Empty(await w.ActivitiesAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LosingTheWall_ClosesTheSessionWithoutAnEntry(bool asGuest)
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var member = await w.Harness.AddMemberAsync("member@test", WallRole.Member);
        w.Harness.ActingUser = member;
        w.Clock.Advance(DateTimeOffset.UtcNow.AddHours(-1) - w.Clock.GetUtcNow());
        var session = await w.StartAsync();

        w.Harness.ActingUser = w.Harness.Owner;
        if (asGuest)
        {
            await w.Harness.WallService.SetMemberRoleAsync(w.Harness.WallId, member.Id, WallRole.Guest);
        }
        else
        {
            var h = w.Harness;
            await new Services.Membership.WallMembershipService(
                    h.DbContextFactory, h.CurrentUser, h.ActivityLog, h.BetaStorage, NullLogger<Services.Membership.WallMembershipService>.Instance)
                .RemoveMemberAsync(h.WallId, member.Id);
        }

        var closed = await w.SessionAsync(session.Id);
        Assert.Equal((session.StartedAt, true), (closed.EndedAt, closed.AutoClosed));
        Assert.Empty(await w.ActivitiesAsync());
    }

    [Fact]
    public async Task MergingAccounts_KeepsTheSessionLinkedToItsEntry()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var source = await w.Harness.AddMemberAsync("old@test", WallRole.Member);
        w.Harness.ActingUser = source;
        var session = await w.StartAsync();
        w.Clock.Advance(Minutes(30));
        await w.Sessions.EndSessionAsync();

        await new Services.AccountMergeService(w.Harness.DbContextFactory, NullLogger<Services.AccountMergeService>.Instance)
            .MergeUsersAsync(source.Id, w.Harness.Owner.Id);

        var moved = await w.SessionAsync(session.Id);
        await using var db = w.Harness.CreateContext();
        var activity = await db.Activities.SingleAsync();
        Assert.Equal((w.Harness.Owner.Id, w.Harness.Owner.Id, activity.Id), (moved.UserId, activity.UserId, moved.ActivityId!.Value));
    }
}
