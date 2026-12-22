// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>The first climb of a day starts a session, once.</summary>
public sealed class SessionAutoStartTests
{
    [Fact]
    public async Task TheFirstClimb_StartsASession_AndTheNextOnesNone()
    {
        using var w = await SessionHistoryWorld.CreateAsync();

        await LogAsync(w, AttemptType.Attempt);
        await LogAsync(w, AttemptType.Send);

        var session = Assert.Single(await AllAsync(w));
        Assert.Equal((w.Harness.WallId, w.Harness.Owner.Id), (session.WallId, session.UserId));
        Assert.Equal(session.Id, (await w.Sessions.GetActiveSessionAsync())!.Id);
    }

    [Fact]
    public async Task ASessionEndedThatDay_StaysEnded_AndTheNextDayStartsANewOne()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        await LogAsync(w, AttemptType.Send);
        w.Clock.Advance(TimeSpan.FromMinutes(30));
        await w.Sessions.EndSessionAsync();

        await LogAsync(w, AttemptType.Flash);
        Assert.Null(await w.Sessions.GetActiveSessionAsync());

        w.Clock.Advance(TimeSpan.FromDays(1));
        await LogAsync(w, AttemptType.Attempt);
        Assert.NotNull(await w.Sessions.GetActiveSessionAsync());
        Assert.Equal(2, (await AllAsync(w)).Count);
    }

    [Fact]
    public async Task ASessionAddedAfterwards_ThatDay_HoldsNothingBack_AndOneEndedOnPurposeStillDoes()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var past = await w.Sessions.AddPastSessionAsync(null, w.Clock.GetUtcNow().AddHours(-6), 60);

        await LogAsync(w, AttemptType.Send);

        var live = await w.Sessions.GetActiveSessionAsync();
        Assert.Equal((w.Harness.WallId, false), (live!.WallId, live.AddedAfterwards));
        Assert.True((await w.SessionAsync(past.Id)).AddedAfterwards);

        w.Clock.Advance(TimeSpan.FromMinutes(30));
        await w.Sessions.EndSessionAsync();
        await LogAsync(w, AttemptType.Flash);
        Assert.Null(await w.Sessions.GetActiveSessionAsync());
    }

    [Fact]
    public async Task ASessionAddedAfterwards_LeavesTheDaysKeyAsItWas_SoTwoDevicesStillMeet()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        await LogAsync(w, AttemptType.Send);
        var before = Assert.Single(await AllAsync(w)).ClientRequestId;
        await using (var db = w.Harness.CreateContext())
        {
            db.ClimbingSessions.RemoveRange(db.ClimbingSessions);
            await db.SaveChangesAsync();
        }

        await w.Sessions.AddPastSessionAsync(null, w.Clock.GetUtcNow().AddHours(-6), 60);
        await LogAsync(w, AttemptType.Flash);

        Assert.Equal(before, (await AllAsync(w)).Single(s => !s.AddedAfterwards).ClientRequestId);
    }

    [Fact]
    public async Task AForgottenSession_IsClosed_AndReplaced()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var old = await w.StartAsync();
        w.Clock.Advance(TimeSpan.FromDays(1));

        await LogAsync(w, AttemptType.Send);

        Assert.True((await w.SessionAsync(old.Id)).AutoClosed);
        Assert.NotEqual(old.Id, (await w.Sessions.GetActiveSessionAsync())!.Id);
    }

    [Fact]
    public async Task AnEveningClimb_AfterAForgottenMorningSession_StartsANewOne()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        w.Clock.Advance(TimeSpan.FromHours(-10));
        var morning = w.Clock.GetUtcNow();
        await LogAsync(w, AttemptType.Send);
        w.Clock.Advance(TimeSpan.FromHours(9));

        await Task.WhenAll(LogAsync(w, AttemptType.Attempt), LogAsync(w, AttemptType.Send));

        var sessions = (await AllAsync(w)).OrderBy(s => s.StartedAt).ToList();
        Assert.Equal(2, sessions.Count);
        Assert.Equal((morning, true), (sessions[0].EndedAt, sessions[0].AutoClosed));
        Assert.Equal(sessions[1].Id, (await w.Sessions.GetActiveSessionAsync())!.Id);
    }

    [Fact]
    public async Task AClimbLoggedAfterwards_OrOnAKiosk_StartsNone()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);

        await LogAsync(w, AttemptType.Send, at: w.Clock.GetUtcNow().AddMinutes(-16));
        await LogAsync(w, AttemptType.Attempt, kiosk: kiosk);

        Assert.Empty(await AllAsync(w));
    }

    [Fact]
    public async Task TheBackdateForm_StartsNone_EvenWhenItsTimeLooksRecent()
    {
        using var w = await SessionHistoryWorld.CreateAsync();

        // 19:00 in Berlin, backdated an hour: the form stores 18:00 local as 18:00 UTC, which is exactly now.
        await LogAsync(w, AttemptType.Send, startsSession: false);

        Assert.Empty(await AllAsync(w));
    }

    [Fact]
    public async Task TwoDevicesAtOnce_StartOne()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var start = Start(w);
        var now = w.Clock.GetUtcNow();

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => start.OnLoggedAsync(w.Harness.Owner.Id, w.Harness.WallId, now)));

        Assert.Single(await AllAsync(w));
    }

    private static SessionAutoStart Start(SessionHistoryWorld w, IKioskContext? kiosk = null) =>
        new(w.Harness.DbContextFactory, NullLogger<SessionAutoStart>.Instance, kiosk, w.Clock);

    private static Task LogAsync(SessionHistoryWorld w, AttemptType type, DateTimeOffset? at = null, IKioskContext? kiosk = null, bool startsSession = true) =>
        new AttemptService(
                w.Harness.DbContextFactory,
                w.Harness.CurrentUser,
                NullLogger<AttemptService>.Instance,
                sessionAutoStart: Start(w, kiosk))
            .LogAttemptAsync(w.BoulderId, type, timestamp: at ?? w.Clock.GetUtcNow(), startsSession: startsSession);

    private static async Task<List<ClimbingSession>> AllAsync(SessionHistoryWorld w)
    {
        await using var db = w.Harness.CreateContext();
        return await db.ClimbingSessions.AsNoTracking().ToListAsync();
    }
}
