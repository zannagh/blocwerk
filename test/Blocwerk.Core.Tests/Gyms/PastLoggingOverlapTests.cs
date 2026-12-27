// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A past session that overlaps one of the same place joins it instead of making a second.</summary>
public sealed class PastLoggingOverlapTests
{
    [Fact]
    public async Task OverlappingOneAddedAfterwards_InTheSameGym_JoinsAndWidensIt()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var (gymId, _) = await GymKit.GymAsync(w.Harness);
        var existing = await w.Sessions.AddPastSessionAsync(gymId, PastLoggingKit.Morning, 60);

        var opened = await w.Sessions.OpenPastSessionAsync(gymId, null, PastLoggingKit.Morning.AddMinutes(30), 90);

        Assert.Equal(existing.Id, opened.Id);
        var stored = Assert.Single(await PastLoggingKit.SessionsAsync(w.Harness));
        Assert.Equal((PastLoggingKit.Morning, (DateTimeOffset?)PastLoggingKit.Morning.AddHours(2)), (stored.StartedAt, stored.EndedAt));
        Assert.NotNull(stored.LoggingOpenedAt);
    }

    [Fact]
    public async Task OverlappingOneInAnotherGym_MakesANewSession()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var (gymId, _) = await GymKit.GymAsync(w.Harness);
        var (otherId, _) = await GymKit.GymAsync(w.Harness, "Other");
        var existing = await w.Sessions.AddPastSessionAsync(gymId, PastLoggingKit.Morning, 60);

        var opened = await w.Sessions.OpenPastSessionAsync(otherId, null, PastLoggingKit.Morning.AddMinutes(30), 90);

        Assert.NotEqual(existing.Id, opened.Id);
        Assert.Equal(2, (await PastLoggingKit.SessionsAsync(w.Harness)).Count);
    }

    [Fact]
    public async Task OverlappingARecordedSession_OpensThatOne_WithItsTimesUnchanged()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var live = await w.StartAsync();
        w.Clock.Advance(TimeSpan.FromHours(1));
        await w.Sessions.EndSessionAsync();
        var recorded = await w.SessionAsync(live.Id);

        var opened = await w.Sessions.OpenPastSessionAsync(null, w.Harness.WallId, recorded.StartedAt.AddMinutes(10), 30);

        Assert.Equal(live.Id, opened.Id);
        var stored = Assert.Single(await PastLoggingKit.SessionsAsync(w.Harness));
        Assert.Equal((recorded.StartedAt, recorded.EndedAt), (stored.StartedAt, stored.EndedAt));
        Assert.False(stored.AddedAfterwards);
        Assert.NotNull(stored.LoggingOpenedAt);
    }

    [Fact]
    public async Task AJoinedRecordedSession_TakesTicks_AndCanBeFinished()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var live = await w.StartAsync();
        w.Clock.Advance(TimeSpan.FromHours(1));
        await w.Sessions.EndSessionAsync();
        var recorded = await w.SessionAsync(live.Id);
        var boulder = await PastLoggingKit.BoulderAsync(w, recorded.StartedAt.AddMinutes(-30));
        await w.Sessions.OpenPastSessionAsync(null, w.Harness.WallId, recorded.StartedAt.AddMinutes(10), 30);

        await PastLoggingKit.AttemptsAs(w.Harness).LogPastAttemptAsync(boulder, AttemptType.Send, live.Id);
        var finished = await w.Sessions.FinishLoggingAsync(live.Id);

        Assert.NotNull(finished);
        Assert.Null(finished.LoggingOpenedAt);
        Assert.Null(await w.Sessions.GetLoggingSessionAsync());

        // A late tick from an offline queue is kept, and a repeated finish answers the session again.
        var late = await PastLoggingKit.AttemptsAs(w.Harness).LogPastAttemptAsync(boulder, AttemptType.Attempt, live.Id);
        Assert.InRange(late.Timestamp, recorded.EndedAt!.Value, recorded.EndedAt.Value.AddMinutes(1));
        Assert.NotNull(await w.Sessions.FinishLoggingAsync(live.Id));
        Assert.NotNull(await w.StartAsync());
    }

    [Fact]
    public async Task TheSameOpenAgain_WithItsKey_AfterAJoin_AnswersThatSession()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var (gymId, _) = await GymKit.GymAsync(w.Harness);
        var existing = await w.Sessions.AddPastSessionAsync(gymId, PastLoggingKit.Morning, 60);
        var key = Guid.NewGuid();

        var first = await w.Sessions.OpenPastSessionAsync(gymId, null, PastLoggingKit.Morning.AddMinutes(30), 90, key);
        var again = await w.Sessions.OpenPastSessionAsync(gymId, null, PastLoggingKit.Morning.AddMinutes(30), 90, key);

        Assert.Equal((existing.Id, existing.Id), (first.Id, again.Id));
        Assert.Single(await PastLoggingKit.SessionsAsync(w.Harness));
    }

    [Fact]
    public async Task TheSameDayOpenedOnTwoDevices_OneAfterTheOther_IsOneSession()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var (gymId, _) = await GymKit.GymAsync(w.Harness);

        var first = await w.Sessions.OpenPastSessionAsync(gymId, null, PastLoggingKit.Morning, 90, Guid.NewGuid());
        var second = await w.Sessions.OpenPastSessionAsync(gymId, null, PastLoggingKit.Morning, 90, Guid.NewGuid());

        Assert.Equal(first.Id, second.Id);
        var stored = Assert.Single(await PastLoggingKit.SessionsAsync(w.Harness));
        Assert.NotNull(stored.LoggingOpenedAt);
    }
}
