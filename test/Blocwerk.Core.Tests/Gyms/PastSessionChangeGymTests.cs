// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A past session in a gym moves only to a day on which its ticked boulders hung.</summary>
public sealed class PastSessionChangeGymTests
{
    private static readonly DateTimeOffset Eighth = new(2026, 3, 8, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ADayBeforeTheBoulderWasSet_IsRefused_TheDayItWasSet_Moves()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        var boulder = kit.World.BoulderId;
        var session = await kit.AddAsync(null, (boulder, AttemptType.Send));
        await kit.ChangeAsync(boulder, b => b.SetOn = new DateOnly(2026, 3, 8));
        var changes = PastChangeKit.Changes(kit.Harness, kit.Climber);
        var into = Assert.Single(await kit.LogsAsync()).Timestamp - session.StartedAt;

        var refusal = await Assert.ThrowsAsync<UserFacingException>(() => changes.ChangeAsync(session.Id, Eighth.AddDays(-1), 60));
        Assert.Equal("1 of your climbs is on a boulder that was not there on Sat 7 Mar.", refusal.Message);

        var changed = await changes.ChangeAsync(session.Id, Eighth, 60);
        Assert.Equal(0, changed!.Held);
        Assert.Equal(Eighth + into, Assert.Single(await kit.LogsAsync()).Timestamp);
        await using var db = kit.Harness.CreateContext();
        Assert.Equal(Eighth, (await db.ClimbingSessions.SingleAsync(s => s.Id == session.Id)).StartedAt);
    }

    [Fact]
    public async Task TicksInTwoSections_MoveTogether()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        var h = kit.Harness;
        var slab = await SectionKit.SectionsAs(h, kit.World.Moderator).AddAsync(kit.World.GymId, "Slab");
        var other = new Boulder { WallId = slab.Id, Name = "Green one", CreatedByUserId = kit.World.Moderator.Id };
        await PastChangeKit.AddAsync(h, other);
        var session = await kit.AddAsync(null, (kit.World.BoulderId, AttemptType.Send), (other.Id, AttemptType.Flash));
        var before = (await kit.LogsAsync()).ToDictionary(a => a.Id, a => a.Timestamp - session.StartedAt);

        var changed = await PastChangeKit.Changes(h, kit.Climber).ChangeAsync(session.Id, Eighth, 90);

        Assert.Equal(0, changed!.Held);
        var after = await kit.LogsAsync();
        Assert.Equal(2, after.Count);
        Assert.All(after, a => Assert.Equal(Eighth + before[a.Id], a.Timestamp));
    }

    [Fact]
    public async Task ASectionClosedSince_RefusesTheChange_AndNothingMoves()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        var session = await kit.AddAsync(null, (kit.World.BoulderId, AttemptType.Send));
        var tick = Assert.Single(await kit.LogsAsync()).Timestamp;
        await using (var db = kit.Harness.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(w => w.Id == kit.World.SectionId).ExecuteUpdateAsync(s => s.SetProperty(w => w.IsActive, false));
        }

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(
            () => PastChangeKit.Changes(kit.Harness, kit.Climber).ChangeAsync(session.Id, Eighth, 90));

        Assert.Equal(GymClimberAccess.NotNow, refusal.Message);
        Assert.Equal(tick, Assert.Single(await kit.LogsAsync()).Timestamp);
        await using var read = kit.Harness.CreateContext();
        Assert.Equal(session.StartedAt, (await read.ClimbingSessions.SingleAsync(s => s.Id == session.Id)).StartedAt);
    }
}
