// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A session ended on purpose holds the next automatic start back for 4 hours after its end, not for the rest of the day,
/// and not at all when it was a short one whose climbs were all deleted.
/// </summary>
public sealed class SessionAutoStartAfterEndedTests
{
    private static readonly DateTimeOffset Trial = new(2026, 3, 10, 12, 28, 2, TimeSpan.Zero);

    [Fact]
    public async Task ATrialTick_Deleted_AndTheSessionEnded_LaterTicksThatDayStartANewOne()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var trial = await TrialAsync(w);

        await LogAtAsync(w, new DateTimeOffset(2026, 3, 10, 16, 58, 0, TimeSpan.Zero));
        await LogAtAsync(w, new DateTimeOffset(2026, 3, 10, 17, 12, 0, TimeSpan.Zero));

        var live = await w.Sessions.GetActiveSessionAsync();
        Assert.NotNull(live);
        Assert.Equal(new DateTimeOffset(2026, 3, 10, 16, 58, 0, TimeSpan.Zero), live.StartedAt);
        var all = await AllAsync(w);
        Assert.Equal(2, all.Count);
        Assert.NotEqual(trial.ClientRequestId, live.ClientRequestId);
    }

    [Fact]
    public async Task ATrialTick_Deleted_AndTheSessionEnded_ATickAt14StartsANewOne()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        await TrialAsync(w);

        await LogAtAsync(w, new DateTimeOffset(2026, 3, 10, 14, 0, 0, TimeSpan.Zero));

        Assert.Equal(new DateTimeOffset(2026, 3, 10, 14, 0, 0, TimeSpan.Zero), (await w.Sessions.GetActiveSessionAsync())!.StartedAt);
    }

    [Fact]
    public async Task ASessionEndedWithAClimb_HoldsBackForAnHour_ButNotAfterFive()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var noon = new DateTimeOffset(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);
        await LogAtAsync(w, noon);
        w.Clock.Advance(TimeSpan.FromMinutes(30));
        await w.Sessions.EndSessionAsync();

        await LogAtAsync(w, noon.AddMinutes(90));
        Assert.Null(await w.Sessions.GetActiveSessionAsync());

        await LogAtAsync(w, noon.AddMinutes(30).AddHours(5));
        Assert.Equal(noon.AddMinutes(30).AddHours(5), (await w.Sessions.GetActiveSessionAsync())!.StartedAt);
        Assert.Equal(2, (await AllAsync(w)).Count);
    }

    [Fact]
    public async Task ShortButWithItsClimbLeft_StillHoldsBack()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        Set(w, Trial);
        await LogAsync(w);
        w.Clock.Advance(TimeSpan.FromSeconds(8));
        await w.Sessions.EndSessionAsync();

        await LogAtAsync(w, new DateTimeOffset(2026, 3, 10, 14, 0, 0, TimeSpan.Zero));

        Assert.Null(await w.Sessions.GetActiveSessionAsync());
    }

    [Fact]
    public async Task TwoDevicesAtOnce_AfterTheTrial_StartOne()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        await TrialAsync(w);
        Set(w, new DateTimeOffset(2026, 3, 10, 16, 58, 0, TimeSpan.Zero));
        var start = new SessionAutoStart(w.Harness.DbContextFactory, NullLogger<SessionAutoStart>.Instance, clock: w.Clock);
        var now = w.Clock.GetUtcNow();

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => start.OnLoggedAsync(w.Harness.Owner.Id, w.Harness.WallId, now)));

        Assert.Equal(2, (await AllAsync(w)).Count);
        Assert.NotNull(await w.Sessions.GetActiveSessionAsync());
    }

    // Production's log: a tick at 12:28:02 starts a session, the tick is deleted, the session ended at 12:28:10.
    private static async Task<ClimbingSession> TrialAsync(SessionHistoryWorld w)
    {
        Set(w, Trial);
        await LogAsync(w);
        await using (var db = w.Harness.CreateContext())
        {
            db.Attempts.RemoveRange(db.Attempts);
            await db.SaveChangesAsync();
        }

        w.Clock.Advance(TimeSpan.FromSeconds(8));
        await w.Sessions.EndSessionAsync();
        var trial = Assert.Single(await AllAsync(w));
        Assert.Equal((Trial, Trial.AddSeconds(8), false), (trial.StartedAt, trial.EndedAt!.Value, trial.AutoClosed));
        return trial;
    }

    private static void Set(SessionHistoryWorld w, DateTimeOffset at) => w.Clock.Advance(at - w.Clock.GetUtcNow());

    private static async Task LogAtAsync(SessionHistoryWorld w, DateTimeOffset at)
    {
        Set(w, at);
        await LogAsync(w);
    }

    private static Task LogAsync(SessionHistoryWorld w) =>
        new AttemptService(
                w.Harness.DbContextFactory,
                w.Harness.CurrentUser,
                NullLogger<AttemptService>.Instance,
                sessionAutoStart: new SessionAutoStart(w.Harness.DbContextFactory, NullLogger<SessionAutoStart>.Instance, clock: w.Clock))
            .LogAttemptAsync(w.BoulderId, AttemptType.Send, timestamp: w.Clock.GetUtcNow());

    private static async Task<List<ClimbingSession>> AllAsync(SessionHistoryWorld w)
    {
        await using var db = w.Harness.CreateContext();
        return await db.ClimbingSessions.AsNoTracking().ToListAsync();
    }
}
