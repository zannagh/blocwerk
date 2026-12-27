// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Gyms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>Joining two accounts that each have a past session open for logging: one stays open, nothing is lost.</summary>
public sealed class AccountMergePastLoggingTests
{
    [Fact]
    public Task BothOpen_TheKeptOnesStaysOpen_Sqlite() => BothOpenAsync(new WallTestHarness());

    [PostgresFact]
    [Trait("Db", "Postgres")]
    public Task BothOpen_TheKeptOnesStaysOpen_Postgres() => BothOpenAsync(new WallTestHarness(PostgresTestDatabase.Create()));

    private static async Task BothOpenAsync(WallTestHarness h)
    {
        using (h)
        {
            await h.SeedWallAsync(holdCount: 0);
            var source = await GymKit.AccountAsync(h, "source");
            var target = await GymKit.AccountAsync(h, "target");
            var start = new DateTimeOffset(2026, 3, 10, 10, 0, 0, TimeSpan.Zero);
            var fromSource = Open(source, start);
            var fromTarget = Open(target, start.AddDays(1));
            await using (var db = h.CreateContext())
            {
                db.ClimbingSessions.AddRange(fromSource, fromTarget);
                await db.SaveChangesAsync();
            }

            await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(source.Id, target.Id);

            await using var after = h.CreateContext();
            var rows = await after.ClimbingSessions.Where(s => s.UserId == target.Id).ToDictionaryAsync(s => s.Id);
            Assert.Equal(2, rows.Count);
            Assert.Null(rows[fromSource.Id].LoggingOpenedAt);
            Assert.NotNull(rows[fromTarget.Id].LoggingOpenedAt);
        }
    }

    private static ClimbingSession Open(User user, DateTimeOffset start) => new()
    {
        UserId = user.Id,
        StartedAt = start,
        EndedAt = start.AddHours(1),
        AddedAfterwards = true,
        LoggingOpenedAt = start.AddDays(2),
    };
}
