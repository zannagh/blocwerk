// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>On a real PostgreSQL: a boulder added, archived, edited or reset while a map that removes its section is published.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresGymMapRemovalTests
{
    [PostgresFact]
    public async Task ABoulderStillBeingAdded_IsWaitedFor_AndMovedAlong()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var (w, slab, revision) = await DraftAsync(h);
        await using var adding = h.CreateContext();
        await using var held = await adding.Database.BeginTransactionAsync();
        adding.Boulders.Add(new Boulder { WallId = w.SectionId, Name = "Late", CreatedByUserId = w.Owner.Id });
        await adding.SaveChangesAsync();

        var publish = GymMapKit.MapsAs(h, w.Moderator).PublishAsync(w.GymId, revision);
        await StillWaitingAsync(publish);
        await held.CommitAsync();
        await publish;

        await using var db = h.CreateContext();
        Assert.Equal([slab, slab], await db.Boulders.IgnoreQueryFilters().Select(b => b.WallId).ToListAsync());
    }

    [PostgresFact]
    public async Task ABoulderAddedDuringAPublish_IsRefused_NotLeftInTheClosedSection()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var (w, _, revision) = await DraftAsync(h);
        await using var blocker = h.CreateContext();
        await using var held = await HoldPublisherAsync(blocker, w);
        var publish = GymMapKit.MapsAs(h, w.Moderator).PublishAsync(w.GymId, revision);
        await StillWaitingAsync(publish);

        var add = SectionBoulderServiceTests.BouldersAs(h, w.Owner).AddAsync(w.SectionId, new SectionBoulderInput("6A", SectionColors.Keys[0], "Late"));
        await StillWaitingAsync(add);
        await held.CommitAsync();
        await publish;

        var refused = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => add);
        Assert.Equal(SectionBoulderService.NotAllowed, refused.Message);
        await using var db = h.CreateContext();
        Assert.Equal(1, await db.Boulders.IgnoreQueryFilters().CountAsync());
    }

    [PostgresFact]
    public async Task ABoulderArchivedOrResetDuringAPublish_IsNotTouchedTwice()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var (w, slab, revision) = await DraftAsync(h);
        await using var blocker = h.CreateContext();
        await using var held = await HoldPublisherAsync(blocker, w);
        var publish = GymMapKit.MapsAs(h, w.Moderator).PublishAsync(w.GymId, revision);
        await StillWaitingAsync(publish);

        var reset = SectionBoulderServiceTests.BouldersAs(h, w.Owner).ResetAsync(w.SectionId);
        var archive = SectionBoulderServiceTests.BouldersAs(h, w.Owner).ArchiveAsync(w.BoulderId);
        await StillWaitingAsync(reset);
        await held.CommitAsync();
        await publish;

        // The reset finds nothing left; the archive was asked about the section the boulder left.
        Assert.Equal(0, await reset);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => archive);
        await using var db = h.CreateContext();
        var boulder = await db.Boulders.IgnoreQueryFilters().SingleAsync();
        Assert.Equal((slab, false), (boulder.WallId, boulder.IsArchived));
    }

    private static async Task<(SectionWorld World, Guid Slab, int Revision)> DraftAsync(WallTestHarness h)
    {
        var w = await SectionKit.WorldAsync(h);
        var slab = (await SectionKit.SectionsAs(h, w.Owner).AddAsync(w.GymId, "Slab")).Id;
        var map = GymMapKit.Map(GymMapKit.Section(slab)) with { Removed = [new(w.SectionId, slab)] };
        return (w, slab, (await GymMapKit.MapsAs(h, w.Owner).SaveDraftAsync(w.GymId, map, 0)).Revision);
    }

    // The publisher's row: the publish stops at its first line in the log, with everything it locks held.
    private static async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> HoldPublisherAsync(
        Data.BlocwerkDbContext blocker, SectionWorld w)
    {
        var held = await blocker.Database.BeginTransactionAsync();
        await blocker.Database.ExecuteSqlRawAsync("SELECT 1 FROM \"Users\" WHERE \"Id\" = {0} FOR UPDATE", w.Moderator.Id);
        return held;
    }

    private static async Task StillWaitingAsync(Task task)
    {
        if (await Task.WhenAny(task, Task.Delay(1500)) == task)
        {
            await task;
            Assert.Fail("It did not wait.");
        }
    }
}
