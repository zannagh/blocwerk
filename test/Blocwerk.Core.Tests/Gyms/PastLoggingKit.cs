// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What the tests of a past session open for logging share: a morning of the world's day, and small reads and writes.</summary>
internal static class PastLoggingKit
{
    /// <summary>10:00 on the world's day: eight hours before its clock, so a session of an hour from here is over.</summary>
    public static readonly DateTimeOffset Morning = SessionHistoryWorld.Evening.AddHours(-8);

    public static AttemptService AttemptsAs(WallTestHarness h, ICurrentUserService? current = null, SessionAutoStart? start = null) =>
        new(h.DbContextFactory, current ?? h.CurrentUser, NullLogger<AttemptService>.Instance, sessionAutoStart: start);

    public static ICurrentUserService Current(User who)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return current;
    }

    public static SessionAutoStart AutoStart(SessionHistoryWorld w) =>
        new(w.Harness.DbContextFactory, NullLogger<SessionAutoStart>.Instance, null, w.Clock);

    public static async Task<List<ClimbingSession>> SessionsAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return await db.ClimbingSessions.IgnoreQueryFilters().AsNoTracking().ToListAsync();
    }

    public static async Task SetOpenedAtAsync(WallTestHarness h, Guid sessionId, DateTimeOffset? at)
    {
        await using var db = h.CreateContext();
        await db.ClimbingSessions.IgnoreQueryFilters().Where(s => s.Id == sessionId).ExecuteUpdateAsync(s => s.SetProperty(x => x.LoggingOpenedAt, at));
    }

    /// <summary>A boulder on the world's wall that was set at the given time.</summary>
    public static async Task<Guid> BoulderAsync(SessionHistoryWorld w, DateTimeOffset createdAt)
    {
        await using var db = w.Harness.CreateContext();
        var boulder = new Boulder { WallId = w.Harness.WallId, Name = "Later", CreatedByUserId = w.Harness.Owner.Id, CreatedAt = createdAt };
        db.Boulders.Add(boulder);
        await db.SaveChangesAsync();
        return boulder.Id;
    }

    public static async Task<List<Attempt>> AttemptsOfAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return await db.Attempts.IgnoreQueryFilters().AsNoTracking().OrderBy(a => a.Timestamp).ToListAsync();
    }
}
