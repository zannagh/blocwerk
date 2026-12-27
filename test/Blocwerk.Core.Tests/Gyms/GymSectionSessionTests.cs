// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The session a climb in a section starts is the gym's, so climbing on in the next section belongs to it.</summary>
public sealed class GymSectionSessionTests
{
    [Fact]
    public async Task ClimbsInTwoSections_GiveOneSession_InTheGym()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var other = await SectionKit.SectionsAs(h, w.Moderator).AddAsync(w.GymId, "Slab");

        await LoggedAsync(h, w, w.SectionId);
        await LoggedAsync(h, w, other.Id);

        var session = Assert.Single(await SessionsAsync(h));
        Assert.Equal((null, (Guid?)w.GymId, w.Moderator.Id), (session.WallId, session.GymId, session.UserId));
    }

    [Fact]
    public async Task OnceEnded_AClimbInAnotherSection_StartsNoneWithin4Hours()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var other = await SectionKit.SectionsAs(h, w.Moderator).AddAsync(w.GymId, "Slab");
        await LoggedAsync(h, w, w.SectionId);
        await using (var db = h.CreateContext())
        {
            // Half an hour, ended on purpose: a short one left empty would hold nothing back.
            await db.ClimbingSessions.ExecuteUpdateAsync(s => s
                .SetProperty(x => x.StartedAt, DateTimeOffset.UtcNow.AddMinutes(-30))
                .SetProperty(x => x.EndedAt, DateTimeOffset.UtcNow));
        }

        await LoggedAsync(h, w, other.Id);

        Assert.NotNull(Assert.Single(await SessionsAsync(h)).EndedAt);
    }

    [Fact]
    public async Task AClimbInTheNextSection_KeepsTheSessionAlive()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var other = await SectionKit.SectionsAs(h, w.Moderator).AddAsync(w.GymId, "Slab");
        var now = DateTimeOffset.UtcNow;
        await using var db = h.CreateContext();
        var boulder = new Boulder { WallId = other.Id, Name = "Blue one", CreatedByUserId = w.Moderator.Id };
        var session = new ClimbingSession { UserId = w.Moderator.Id, GymId = w.GymId, StartedAt = now.AddHours(-1) };
        db.AddRange(boulder, session, new Attempt { BoulderId = boulder.Id, UserId = w.Moderator.Id, Timestamp = now });
        await db.SaveChangesAsync();
        var quiet = await SessionClosing.ClosesAtAsync(db, new ClimbingSession { UserId = w.Owner.Id, GymId = w.GymId, StartedAt = session.StartedAt }, now);

        Assert.Equal(quiet.AddHours(1), await SessionClosing.ClosesAtAsync(db, session, now), TimeSpan.FromSeconds(1));
    }

    private static Task LoggedAsync(WallTestHarness h, SectionWorld w, Guid sectionId) =>
        new SessionAutoStart(h.DbContextFactory, NullLogger<SessionAutoStart>.Instance).OnLoggedAsync(w.Moderator.Id, sectionId, DateTimeOffset.UtcNow);

    private static async Task<List<ClimbingSession>> SessionsAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return await db.ClimbingSessions.AsNoTracking().ToListAsync();
    }
}
