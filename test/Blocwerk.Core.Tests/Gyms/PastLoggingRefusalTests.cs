// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>While a past session is open for logging no live one starts: not by hand, not with a climb.</summary>
public sealed class PastLoggingRefusalTests
{
    [Fact]
    public async Task EveryLiveStart_IsRefused_WithWhereToFinishIt()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var (gymId, _) = await GymKit.GymAsync(w.Harness);
        await w.Sessions.OpenPastSessionAsync(null, null, PastLoggingKit.Morning, 60);

        var messages = new[]
        {
            (await Assert.ThrowsAsync<UserFacingException>(() => w.Sessions.StartGymSessionAsync(gymId))).Message,
            (await Assert.ThrowsAsync<UserFacingException>(() => w.Sessions.StartGradeSessionAsync())).Message,
            (await Assert.ThrowsAsync<UserFacingException>(() => w.Sessions.StartSessionAsync(w.Harness.WallId))).Message,
        };

        Assert.All(messages, m => Assert.Contains("Finish it on the website or in the newest app first", m));
        Assert.Single(await PastLoggingKit.SessionsAsync(w.Harness));
    }

    [Fact]
    public async Task ALoggedClimbOnAWall_StartsNoLiveSession_ButIsSaved()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        await w.Sessions.OpenPastSessionAsync(null, null, PastLoggingKit.Morning, 60);

        await PastLoggingKit.AttemptsAs(w.Harness, start: PastLoggingKit.AutoStart(w))
            .LogAttemptAsync(w.BoulderId, AttemptType.Send, timestamp: w.Clock.GetUtcNow());

        Assert.Single(await PastLoggingKit.AttemptsOfAsync(w.Harness));
        Assert.Null(await w.Sessions.GetActiveSessionAsync());
        Assert.Single(await PastLoggingKit.SessionsAsync(w.Harness));
    }
}
