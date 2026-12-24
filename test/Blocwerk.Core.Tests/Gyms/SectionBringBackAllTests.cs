// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The gym's team brings back at once what one climber marked as gone.</summary>
public sealed class SectionBringBackAllTests
{
    private static readonly SectionBoulderInput Red6A = new("6A", "red");

    [Fact]
    public async Task AllThatOneClimberMarked_ComesBack_AndNothingElse()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await SectionOpenEditingTests.SwitchAsync(h, w, true);
        var (vandal, other) = (await GymKit.AccountAsync(h, "vandal"), await GymKit.AccountAsync(h, "other"));
        var team = SectionOpenEditingTests.As(h, w.Moderator);
        var sections = SectionKit.SectionsAs(h, w.Moderator);
        var (slab, barn) = ((await sections.AddAsync(w.GymId, "Slab")).Id, (await sections.AddAsync(w.GymId, "Barn")).Id);
        var (onSlab, inBarn) = ((await team.AddAsync(slab, Red6A)).Id, (await team.AddAsync(barn, Red6A)).Id);
        var (byOther, takenDown) = (await SectionKit.BoulderAsync(h, w), await SectionKit.BoulderAsync(h, w));
        var (byTeam, withReset) = (await SectionKit.BoulderAsync(h, w), await SectionKit.BoulderAsync(h, w));
        foreach (var id in new[] { w.BoulderId, onSlab, inBarn, takenDown, byTeam, withReset })
        {
            await SectionOpenEditingTests.As(h, vandal).ArchiveAsync(id);
        }

        await SectionOpenEditingTests.As(h, other).ArchiveAsync(byOther);
        await using (var db = h.CreateContext())
        {
            await SectionBoulders.TakeDownAsync(db, takenDown, BoulderTakeDown.ByGym, CancellationToken.None);
        }

        // Back once, and then gone because of somebody else.
        await team.BringBackAsync(byTeam);
        await team.ArchiveAsync(byTeam);
        await team.BringBackAsync(withReset);
        Assert.Equal(1, await team.ResetAsync(w.SectionId));
        await sections.SetArchivedAsync(barn, true);

        // Barred by now, which is when a team wants this most.
        await SectionOpenEditingTests.BarAsync(h, w, vandal);

        Assert.Equal(2, (await team.GetAsync(w.BoulderId))!.GoneBySamePerson);
        Assert.Equal(1, (await team.GetAsync(byOther))!.GoneBySamePerson);
        Assert.Equal(0, (await team.GetAsync(byTeam))!.GoneBySamePerson);
        Assert.Equal(new SectionBringBack(2, 0), await team.BringBackAllAsync(w.BoulderId));

        await using var after = h.CreateContext();
        var standing = await after.Boulders.IgnoreQueryFilters().Where(b => !b.IsArchived).Select(b => b.Id).ToListAsync();
        Assert.Equal(new[] { w.BoulderId, onSlab }.Order(), standing.Order());
        Assert.Equal(BoulderTakeDown.ByGym, (await after.Boulders.IgnoreQueryFilters().SingleAsync(b => b.Id == takenDown)).TakenDown);
        var log = (await SectionOpenEditingTests.LogAsync(h, w.GymId)).Where(e => e.Type == GymLogType.BouldersBroughtBack).ToList();
        Assert.All(log, e => Assert.Equal((w.Moderator.Id, (Guid?)vandal.Id), (e.ActorId, e.SubjectUserId)));
        Assert.Equal(new[] { $"1 in section {w.SectionId}", $"1 in section {slab}" }.Order(), log.Select(e => e.Details!).Order());

        // Nobody left to undo: it stands again, the team archived it, it was taken down.
        foreach (var id in new[] { w.BoulderId, byTeam, takenDown })
        {
            var refusal = await Assert.ThrowsAsync<UserFacingException>(() => team.BringBackAllAsync(id));
            Assert.Equal(SectionBoulderService.NobodyToUndoMessage, refusal.Message);
        }
    }

    /// <summary>What a regular rightly marked months ago stays gone when they mark one wrongly.</summary>
    [Fact]
    public async Task ItGoesBackSevenDaysBeforeTheChosenOne_AndUpToNow()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await SectionOpenEditingTests.SwitchAsync(h, w, true);
        var climber = SectionOpenEditingTests.As(h, await GymKit.AccountAsync(h, "climber"));
        var team = SectionOpenEditingTests.As(h, w.Moderator);
        var chosen = DateTimeOffset.UtcNow.AddDays(-20);
        var (justInside, justOutside, later) = (await SectionKit.BoulderAsync(h, w), await SectionKit.BoulderAsync(h, w), await SectionKit.BoulderAsync(h, w));
        foreach (var (id, at) in new[]
        {
            (w.BoulderId, chosen), (justInside, chosen.AddDays(-7).AddMinutes(1)), (justOutside, chosen.AddDays(-7).AddMinutes(-1)), (later, chosen.AddDays(19)),
        })
        {
            await climber.ArchiveAsync(id);
            await using var db = h.CreateContext();
            await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == id).ExecuteUpdateAsync(s => s.SetProperty(b => b.ArchivedAt, at));
            await db.GymLog.Where(e => e.Details == $"boulder {id}").ExecuteUpdateAsync(s => s.SetProperty(e => e.Timestamp, at));
        }

        // From the latest one only itself is near enough; from the oldest one all of them came after it.
        Assert.Equal(1, (await team.GetAsync(later))!.GoneBySamePerson);
        Assert.Equal(4, (await team.GetAsync(justOutside))!.GoneBySamePerson);
        Assert.Equal(3, (await team.GetAsync(w.BoulderId))!.GoneBySamePerson);
        Assert.Equal(new SectionBringBack(3, 0), await team.BringBackAllAsync(w.BoulderId));

        Assert.Equal([justOutside], (await team.ListAsync(w.SectionId, archived: true))!.Boulders.Select(b => b.Id));
    }

    [Fact]
    public async Task OnlyThisGymsTeam_BringsAllBack()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await SectionOpenEditingTests.SwitchAsync(h, w, true);
        var climber = await GymKit.AccountAsync(h, "climber");
        await SectionOpenEditingTests.As(h, climber).ArchiveAsync(w.BoulderId);
        var (_, elsewhere) = await GymKit.GymAsync(h, "Another gym");
        var root = await GymKit.AccountAsync(h, "root", appAdmin: true);
        foreach (var who in new[] { climber, elsewhere, root })
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => SectionOpenEditingTests.As(h, who).BringBackAllAsync(w.BoulderId));
        }

        Assert.True((await SectionOpenEditingTests.As(h, w.Moderator).GetAsync(w.BoulderId))!.Boulder.IsArchived);
    }

    [Fact]
    public async Task WhatDoesNotFit_StaysInTheArchive_TheLatestComesFirst()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await SectionOpenEditingTests.SwitchAsync(h, w, true);
        var climber = SectionOpenEditingTests.As(h, await GymKit.AccountAsync(h, "climber"));
        var team = SectionOpenEditingTests.As(h, w.Moderator);
        var later = await SectionKit.BoulderAsync(h, w);
        await climber.ArchiveAsync(w.BoulderId);
        await climber.ArchiveAsync(later);
        await using (var db = h.CreateContext())
        {
            db.Boulders.AddRange(Enumerable.Range(1, SectionBoulderService.MaxStanding - 1)
                .Select(i => new Boulder { WallId = w.SectionId, Name = $"B{i}", CreatedByUserId = w.Moderator.Id }));
            await db.SaveChangesAsync();
        }

        Assert.Equal(new SectionBringBack(1, 1), await team.BringBackAllAsync(w.BoulderId));
        Assert.False((await team.GetAsync(later))!.Boulder.IsArchived);
        Assert.Equal(new SectionBringBack(0, 1), await team.BringBackAllAsync(w.BoulderId));
    }

    /// <summary>The time in the log and the one at the boulder are compared: they have to be stored alike.</summary>
    [PostgresFact]
    [Trait("Db", "Postgres")]
    public async Task OnPostgres_WhoArchivedIt_IsFoundAgain()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var w = await SectionKit.WorldAsync(h);
        await SectionOpenEditingTests.SwitchAsync(h, w, true);
        var climber = SectionOpenEditingTests.As(h, await GymKit.AccountAsync(h, "climber"));
        var ids = new List<Guid> { w.BoulderId };
        for (var i = 0; i < 9; i++)
        {
            ids.Add(await SectionKit.BoulderAsync(h, w));
        }

        foreach (var id in ids)
        {
            await climber.ArchiveAsync(id);
        }

        var team = SectionOpenEditingTests.As(h, w.Moderator);
        Assert.Equal(10, (await team.GetAsync(w.BoulderId))!.GoneBySamePerson);
        Assert.Equal(new SectionBringBack(10, 0), await team.BringBackAllAsync(w.BoulderId));
    }
}
