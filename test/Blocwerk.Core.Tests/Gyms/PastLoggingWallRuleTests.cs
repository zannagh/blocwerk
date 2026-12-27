// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A tick into a past session on a wall needs the wall: a member of it, and a boulder that was climbable.</summary>
public sealed class PastLoggingWallRuleTests
{
    private static readonly DateTimeOffset Start = PastLoggingKit.Morning.AddDays(-1);

    [Fact]
    public async Task SomebodyNoLongerAMember_CannotTickIntoTheirSessionThere()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var boulder = await PastLoggingKit.BoulderAsync(w, Start.AddMinutes(-30));
        var gone = await GymKit.AccountAsync(w.Harness, "gone");
        var session = await OpenForAsync(w, gone);

        await Assert.ThrowsAnyAsync<InvalidOperationException>(
            () => PastLoggingKit.AttemptsAs(w.Harness, PastLoggingKit.Current(gone)).LogPastAttemptAsync(boulder, AttemptType.Send, session.Id));

        Assert.Empty(await PastLoggingKit.AttemptsOfAsync(w.Harness));
    }

    [Fact]
    public async Task ADraftOnTheWall_IsNeverTicked()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var draft = await PastLoggingKit.BoulderAsync(w, Start.AddMinutes(-30));
        await using (var db = w.Harness.CreateContext())
        {
            await db.Boulders.Where(b => b.Id == draft).ExecuteUpdateAsync(s => s.SetProperty(b => b.IsDraft, true));
        }

        var session = await w.Sessions.OpenPastSessionAsync(null, w.Harness.WallId, Start, 60);

        var refused = await Assert.ThrowsAsync<UserFacingException>(
            () => PastLoggingKit.AttemptsAs(w.Harness).LogPastAttemptAsync(draft, AttemptType.Send, session.Id));
        Assert.Equal(AttemptService.NotInPastSessionMessage, refused.Message);
        Assert.Empty(await PastLoggingKit.AttemptsOfAsync(w.Harness));
    }

    // Opened while they were a member: the session stays theirs after they left.
    private static async Task<ClimbingSession> OpenForAsync(SessionHistoryWorld w, User who)
    {
        var session = new ClimbingSession
        {
            UserId = who.Id, WallId = w.Harness.WallId, StartedAt = Start, EndedAt = Start.AddHours(1), AddedAfterwards = true,
            LoggingOpenedAt = Start.AddDays(1),
        };
        await using var db = w.Harness.CreateContext();
        db.ClimbingSessions.Add(session);
        await db.SaveChangesAsync();
        return session;
    }
}
