// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Opening a past session on PostgreSQL: two devices at the same moment leave one open.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresPastLoggingTests
{
    [PostgresFact]
    public async Task TwoDevicesOpeningAtOnce_LeaveOneOpen_AndTheOtherIsToldToFinishIt()
    {
        using var w = await SessionHistoryWorld.CreateAsync(PostgresTestDatabase.Create());
        var (gymId, _) = await GymKit.GymAsync(w.Harness);
        var (first, second) = (w.SessionsFrom(null), w.SessionsFrom(null));

        var results = await Task.WhenAll(
            TryOpenAsync(first, gymId, PastLoggingKit.Morning, Guid.NewGuid()),
            TryOpenAsync(second, gymId, PastLoggingKit.Morning.AddHours(3), Guid.NewGuid()));

        var refused = Assert.Single(results, r => r.Error is not null);
        Assert.Single(results, r => r.Session is not null);
        Assert.Equal(SessionService.StillLoggingMessage(new DateOnly(2026, 3, 10)), Assert.IsType<UserFacingException>(refused.Error).Message);
        var rows = await PastLoggingKit.SessionsAsync(w.Harness);
        Assert.Equal(1, rows.Count(s => s.LoggingOpenedAt is not null));
        Assert.Single(rows);
    }

    private static async Task<(ClimbingSession? Session, Exception? Error)> TryOpenAsync(
        ISessionService sessions, Guid gymId, DateTimeOffset start, Guid key)
    {
        try
        {
            return (await sessions.OpenPastSessionAsync(gymId, null, start, 60, key), null);
        }
        catch (Exception ex)
        {
            return (null, ex);
        }
    }
}
