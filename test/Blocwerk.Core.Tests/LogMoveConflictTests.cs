// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services.Activities;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using static Blocwerk.Core.Tests.LogMoveKit;

namespace Blocwerk.Core.Tests;

/// <summary>A move that loses to another change of the same climb or entry is tried again, then answered with 409.</summary>
public sealed class LogMoveConflictTests
{
    [Fact]
    public async Task TwoLostSaves_AreTriedAgain_AndTheThirdMoves()
    {
        using var h = new WallTestHarness();
        var boulder = await BoulderAsync(h);
        var tick = await TickAsync(h, boulder, Day);
        var contexts = new InterceptedDbContextFactory(h.DbContextFactory.ConnectionString, [new ConflictingSaves(2)]);

        var moved = await Service(h, h.Owner, contexts).MoveAttemptAsync(tick.Id, At(Day.AddDays(-3)));

        Assert.Equal(Day.AddDays(-3), moved!.To.Stored);
        Assert.Equal(Day.AddDays(-3), (await AttemptAsync(h, tick.Id)).Timestamp);
    }

    [Fact]
    public async Task ThreeLostSaves_Answer409_AndNothingIsWritten()
    {
        using var h = new WallTestHarness();
        var boulder = await BoulderAsync(h);
        var tick = await TickAsync(h, boulder, Day);
        var contexts = new InterceptedDbContextFactory(h.DbContextFactory.ConnectionString, [new ConflictingSaves(3)]);
        var moves = Service(h, h.Owner, contexts);

        var answer = await new MeAttemptsController(h.AttemptService)
            .Move(tick.Id, new MoveLogRequest { At = Day.AddDays(-3) }, moves, default);

        var refused = Assert.IsType<ObjectResult>(answer);
        Assert.Equal(409, refused.StatusCode);
        Assert.Contains(LogMoveConflictException.Text, System.Text.Json.JsonSerializer.Serialize(refused.Value), StringComparison.Ordinal);
        var stored = await AttemptAsync(h, tick.Id);
        Assert.Equal((Day, tick.ActivityId), (stored.Timestamp, stored.ActivityId));
    }
}
