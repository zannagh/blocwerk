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
/// The day's key of an automatic start after a session of that day was deleted, and a picked clock time in a short session.
/// </summary>
public sealed class SessionAutoStartDayKeyTests
{
    private static readonly DateTimeOffset Noon = new(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AfterTheDaysFirstSessionIsDeleted_TheNextStartStillHappens()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var first = await SessionFromAsync(w, Noon);
        await SessionFromAsync(w, Noon.AddHours(5));
        await DeleteAsync(w, first);

        await LogAtAsync(w, Noon.AddHours(10));

        Assert.Equal(Noon.AddHours(10), (await w.Sessions.GetActiveSessionAsync())?.StartedAt);
        var keys = (await AllAsync(w)).Select(s => s.ClientRequestId).ToList();
        Assert.Equal(2, keys.Distinct().Count());
    }

    [Fact]
    public async Task AfterADeletedSession_TwoDevicesAtOnce_StillStartOne()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var first = await SessionFromAsync(w, Noon);
        await SessionFromAsync(w, Noon.AddHours(5));
        await DeleteAsync(w, first);
        Set(w, Noon.AddHours(10));
        var now = w.Clock.GetUtcNow();

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Start(w).OnLoggedAsync(w.Harness.Owner.Id, w.Harness.WallId, now)));

        Assert.Equal(2, (await AllAsync(w)).Count);
        Assert.NotNull(await w.Sessions.GetActiveSessionAsync());
    }

    [Fact]
    public async Task AShortSessionWhoseClimbWasPickedToAClockTimeInIt_StillHoldsBack()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        await using (var db = w.Harness.CreateContext())
        {
            (await db.Users.SingleAsync(u => u.Id == w.Harness.Owner.Id)).TimeZoneId = "Europe/Berlin";
            await db.SaveChangesAsync();
        }

        await LogAtAsync(w, Noon);
        await using (var db = w.Harness.CreateContext())
        {
            // Moved by hand to 13:00:05 picked in Berlin, stored at offset zero: the instant 12:00:05 UTC, inside the session.
            var tick = await db.Attempts.SingleAsync();
            (tick.Timestamp, tick.TimeIsWallClock) = (new DateTimeOffset(2026, 3, 10, 13, 0, 5, TimeSpan.Zero), true);
            await db.SaveChangesAsync();
        }

        w.Clock.Advance(TimeSpan.FromSeconds(8));
        await w.Sessions.EndSessionAsync();
        await LogAtAsync(w, Noon.AddHours(2));

        Assert.Null(await w.Sessions.GetActiveSessionAsync());
        Assert.Single(await AllAsync(w));
    }

    [Fact]
    public Task AnotherDeviceSavingBetweenReadAndInsert_StillMakesOne() => OtherDeviceBetweenAsync(null);

    [PostgresFact]
    public Task AnotherDeviceSavingBetweenReadAndInsert_StillMakesOne_OnPostgres() => OtherDeviceBetweenAsync(PostgresTestDatabase.Create());

    // Device B reads the day's sessions; before it picks or saves its key, device A starts and commits.
    private static async Task OtherDeviceBetweenAsync(PostgresTestDatabase? postgres)
    {
        using var w = await SessionHistoryWorld.CreateAsync(postgres);
        var (user, wall, now) = (w.Harness.Owner.Id, w.Harness.WallId, w.Clock.GetUtcNow());
        var deviceB = new InterceptedDbContextFactory(
            w.Harness.DbContextFactory.ConnectionString, [new OtherDeviceStartsFirst(() => Start(w).OnLoggedAsync(user, wall, now))]);

        await new SessionAutoStart(deviceB, NullLogger<SessionAutoStart>.Instance, clock: w.Clock).OnLoggedAsync(user, wall, now);

        Assert.Single(await AllAsync(w));
    }

    // A session started by a tick at <paramref name="at"/> and ended on purpose half an hour later, its tick kept.
    private static async Task<ClimbingSession> SessionFromAsync(SessionHistoryWorld w, DateTimeOffset at)
    {
        await LogAtAsync(w, at);
        w.Clock.Advance(TimeSpan.FromMinutes(30));
        await w.Sessions.EndSessionAsync();
        return (await AllAsync(w)).Single(s => s.StartedAt == at);
    }

    private static async Task DeleteAsync(SessionHistoryWorld w, ClimbingSession session)
    {
        await using var db = w.Harness.CreateContext();
        await db.ClimbingSessions.Where(s => s.Id == session.Id).ExecuteDeleteAsync();
    }

    private static SessionAutoStart Start(SessionHistoryWorld w) =>
        new(w.Harness.DbContextFactory, NullLogger<SessionAutoStart>.Instance, clock: w.Clock);

    private static void Set(SessionHistoryWorld w, DateTimeOffset at) => w.Clock.Advance(at - w.Clock.GetUtcNow());

    private static async Task LogAtAsync(SessionHistoryWorld w, DateTimeOffset at)
    {
        Set(w, at);
        await new AttemptService(w.Harness.DbContextFactory, w.Harness.CurrentUser, NullLogger<AttemptService>.Instance, sessionAutoStart: Start(w))
            .LogAttemptAsync(w.BoulderId, AttemptType.Send, timestamp: at);
    }

    private static async Task<List<ClimbingSession>> AllAsync(SessionHistoryWorld w)
    {
        await using var db = w.Harness.CreateContext();
        return await db.ClimbingSessions.AsNoTracking().ToListAsync();
    }
}
