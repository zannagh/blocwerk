// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Sessions;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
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
    public async Task ATickInASectionClosedSince_Answers403WithTheReason_AndNothingIsHalfMoved()
    {
        using var kit = await PastBoulderKit.CreateAsync();
        var h = kit.Harness;
        var slab = await SectionKit.SectionsAs(h, kit.World.Moderator).AddAsync(kit.World.GymId, "Slab");
        var other = new Boulder { WallId = slab.Id, Name = "Green one", CreatedByUserId = kit.World.Moderator.Id };
        await PastChangeKit.AddAsync(h, other);
        var session = await kit.AddAsync(null, (kit.World.BoulderId, AttemptType.Send), (other.Id, AttemptType.Flash));
        var ticks = (await kit.LogsAsync()).ToDictionary(a => a.Id, a => a.Timestamp);
        var entry = await LogMoveKit.ActivityAsync(h, session.ActivityId!.Value);
        await using (var db = h.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(w => w.Id == slab.Id).ExecuteUpdateAsync(s => s.SetProperty(w => w.IsActive, false));
        }

        var answer = await new MePastLoggingController(GymKit.SessionsAs(h, kit.Climber)).ChangeTime(
            session.Id,
            new PastSessionTimeRequest { StartedAt = Eighth.ToString("O"), Minutes = 90 },
            PastChangeKit.Changes(h, kit.Climber),
            default);

        var refused = Assert.IsType<ObjectResult>(answer);
        Assert.Equal(403, refused.StatusCode);
        Assert.Contains(PastSessionSectionClosedException.For("Slab"), JsonSerializer.Serialize(refused.Value), StringComparison.Ordinal);
        Assert.Equal(ticks, (await kit.LogsAsync()).ToDictionary(a => a.Id, a => a.Timestamp));
        var after = await LogMoveKit.ActivityAsync(h, session.ActivityId.Value);
        Assert.Equal((entry!.StartedAt, entry.LastEventAt), (after!.StartedAt, after.LastEventAt));
        await using var read = h.CreateContext();
        var stored = await read.ClimbingSessions.IgnoreQueryFilters().SingleAsync(x => x.Id == session.Id);
        Assert.Equal((session.StartedAt, session.EndedAt), (stored.StartedAt, stored.EndedAt));
    }
}
