// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Ticks logged into a past session on a home wall: which boulders, who may, and where they sit in time.</summary>
public sealed class PastLoggingTimeTests
{
    private static readonly DateTimeOffset Start = PastLoggingKit.Morning.AddDays(-1);

    [Fact]
    public async Task OnAWall_AWallBoulderMadeBeforeTheEnd_IsAccepted_OneMadeAfterIt_IsRefused()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var before = await PastLoggingKit.BoulderAsync(w, Start.AddMinutes(30));
        var after = await PastLoggingKit.BoulderAsync(w, Start.AddMinutes(90));
        var session = await w.Sessions.OpenPastSessionAsync(null, w.Harness.WallId, Start, 60);

        await PastLoggingKit.AttemptsAs(w.Harness).LogPastAttemptAsync(before, AttemptType.Send, session.Id);
        var refused = await Assert.ThrowsAsync<UserFacingException>(
            () => PastLoggingKit.AttemptsAs(w.Harness).LogPastAttemptAsync(after, AttemptType.Send, session.Id));

        Assert.Equal(AttemptService.NotInPastSessionMessage, refused.Message);
        Assert.Single(await PastLoggingKit.AttemptsOfAsync(w.Harness));
    }

    [Fact]
    public async Task WhenTheWindowHasRunOut_TwoAttemptsStayTwo_InOrder_AtTheEnd()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var boulder = await PastLoggingKit.BoulderAsync(w, Start.AddMinutes(10));
        var session = await w.Sessions.OpenPastSessionAsync(null, w.Harness.WallId, Start, 60);
        await PastLoggingKit.SetOpenedAtAsync(w.Harness, session.Id, DateTimeOffset.UtcNow.AddHours(-5));
        var attempts = PastLoggingKit.AttemptsAs(w.Harness);

        var first = await attempts.LogPastAttemptAsync(boulder, AttemptType.Attempt, session.Id);
        var second = await attempts.LogPastAttemptAsync(boulder, AttemptType.Attempt, session.Id);

        Assert.Equal(2, (await PastLoggingKit.AttemptsOfAsync(w.Harness)).Count);
        Assert.True(second.Timestamp > first.Timestamp);
        var end = Start.AddMinutes(60);
        Assert.All([first, second], a => Assert.True(a.Timestamp >= end && a.Timestamp < end.AddMinutes(1)));
    }

    [Fact]
    public async Task AFinishedSession_StillTakesATick_AtItsEnd()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var boulder = await PastLoggingKit.BoulderAsync(w, Start.AddMinutes(10));
        var session = await w.Sessions.OpenPastSessionAsync(null, w.Harness.WallId, Start, 60);
        await w.Sessions.FinishLoggingAsync(session.Id);

        var tick = await PastLoggingKit.AttemptsAs(w.Harness).LogPastAttemptAsync(boulder, AttemptType.Send, session.Id);

        Assert.Equal(Start.AddMinutes(60), tick.Timestamp);
    }

    [Fact]
    public async Task SomebodyElsesSession_IsNotFound()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var boulder = await PastLoggingKit.BoulderAsync(w, Start.AddMinutes(10));
        var session = await w.Sessions.OpenPastSessionAsync(null, w.Harness.WallId, Start, 60);
        w.Harness.ActingUser = await GymKit.AccountAsync(w.Harness, "somebody-else");

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => PastLoggingKit.AttemptsAs(w.Harness).LogPastAttemptAsync(boulder, AttemptType.Send, session.Id));

        Assert.Equal(AttemptService.PastSessionNotFoundMessage, refused.Message);
        Assert.Empty(await PastLoggingKit.AttemptsOfAsync(w.Harness));
    }

    [Fact]
    public async Task APastTick_StartsNoLiveSession()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var boulder = await PastLoggingKit.BoulderAsync(w, Start.AddMinutes(10));
        var session = await w.Sessions.OpenPastSessionAsync(null, w.Harness.WallId, Start, 60);

        await PastLoggingKit.AttemptsAs(w.Harness, start: PastLoggingKit.AutoStart(w)).LogPastAttemptAsync(boulder, AttemptType.Send, session.Id);

        Assert.Null(await w.Sessions.GetActiveSessionAsync());
        Assert.Single(await PastLoggingKit.SessionsAsync(w.Harness));
    }
}
