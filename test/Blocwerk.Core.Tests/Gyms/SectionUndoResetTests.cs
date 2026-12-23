// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The gym's team undoes a reset that was a mistake.</summary>
public sealed class SectionUndoResetTests
{
    private static readonly SectionBoulderInput Red6A = new("6A", "red");

    [Fact]
    public async Task WhatWentWithTheReset_ComesBack_AndNothingElse()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var team = SectionOpenEditingTests.As(h, w.Moderator);
        var sections = SectionKit.SectionsAs(h, w.Moderator);
        var slab = (await sections.AddAsync(w.GymId, "Slab")).Id;
        var onSlab = (await team.AddAsync(slab, Red6A)).Id;
        var (goneBefore, takenDown, backAlready) = (await SectionKit.BoulderAsync(h, w), await SectionKit.BoulderAsync(h, w), await SectionKit.BoulderAsync(h, w));
        await team.ArchiveAsync(goneBefore);
        await team.ResetAsync(slab);
        Assert.Equal(3, await team.ResetAsync(w.SectionId));
        await using (var db = h.CreateContext())
        {
            await SectionBoulders.TakeDownAsync(db, takenDown, BoulderTakeDown.ByGym, CancellationToken.None);
        }

        // Back one by one, and gone again on its own since.
        await team.BringBackAsync(backAlready);
        await team.ArchiveAsync(backAlready);
        var added = (await team.AddAsync(w.SectionId, Red6A)).Id;
        await sections.RenameAsync(w.SectionId, "Big cave");

        var reset = (await team.ListAsync(w.SectionId))!.LastReset!;
        Assert.Equal(1, reset.Boulders);
        Assert.Equal(new SectionBringBack(1, 0), await team.UndoResetAsync(w.SectionId, reset.At));

        var list = (await team.ListAsync(w.SectionId))!;
        Assert.Equal(new[] { w.BoulderId, added }.Order(), list.Boulders.Select(b => b.Id).Order());
        Assert.Null(list.LastReset);
        Assert.True((await team.GetAsync(onSlab))!.Boulder.IsArchived);
        var entry = Assert.Single(await SectionOpenEditingTests.LogAsync(h, w.GymId), e => e.Type == GymLogType.SectionResetUndone);
        Assert.Equal((w.Moderator.Id, "1 boulders in Big cave"), (entry.ActorId, entry.Details));
        await RefusedAsync(team, w.SectionId, reset.At);
    }

    [Fact]
    public async Task OfTwoResets_TheLatestIsOffered_ThenTheOneBefore()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var team = SectionOpenEditingTests.As(h, w.Moderator);
        await team.ResetAsync(w.SectionId);
        var second = (await team.AddAsync(w.SectionId, Red6A)).Id;
        await team.ResetAsync(w.SectionId);

        await team.UndoResetAsync(w.SectionId, (await team.ListAsync(w.SectionId))!.LastReset!.At);
        Assert.Equal([second], (await team.ListAsync(w.SectionId))!.Boulders.Select(b => b.Id));
        await team.UndoResetAsync(w.SectionId, (await team.ListAsync(w.SectionId))!.LastReset!.At);
        Assert.Equal(2, (await team.ListAsync(w.SectionId))!.Boulders.Count);
    }

    [Fact]
    public async Task AfterSevenDays_AndInAClosedSection_ItIsNotOfferedAndRefused()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var team = SectionOpenEditingTests.As(h, w.Moderator);
        var sections = SectionKit.SectionsAs(h, w.Moderator);
        await team.ResetAsync(w.SectionId);

        var inside = await MoveAsync(DateTimeOffset.UtcNow.AddDays(-7).AddMinutes(5));
        Assert.Equal(new SectionLastReset(inside, 1), (await team.ListAsync(w.SectionId))!.LastReset);
        await sections.SetArchivedAsync(w.SectionId, true);
        Assert.Null((await team.ListAsync(w.SectionId))!.LastReset);
        await Assert.ThrowsAnyAsync<Exception>(() => team.UndoResetAsync(w.SectionId, inside));
        await sections.SetArchivedAsync(w.SectionId, false);

        var outside = await MoveAsync(DateTimeOffset.UtcNow.AddDays(-7).AddMinutes(-5));
        Assert.Null((await team.ListAsync(w.SectionId))!.LastReset);
        await RefusedAsync(team, w.SectionId, outside);
        Assert.Empty((await team.ListAsync(w.SectionId))!.Boulders);

        async Task<DateTimeOffset> MoveAsync(DateTimeOffset at)
        {
            await using var db = h.CreateContext();
            await db.Boulders.IgnoreQueryFilters().Where(b => b.WallId == w.SectionId).ExecuteUpdateAsync(s => s.SetProperty(b => b.ArchivedAt, at));
            await db.GymLog.Where(e => e.Type == GymLogType.SectionReset).ExecuteUpdateAsync(s => s.SetProperty(e => e.Timestamp, at));
            return at;
        }
    }

    [Fact]
    public async Task OnlyThisGymsTeam_UndoesIt_AndOnlyTheySeeThatItCanBe()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await SectionOpenEditingTests.SwitchAsync(h, w, true);
        var team = SectionOpenEditingTests.As(h, w.Moderator);
        await team.ResetAsync(w.SectionId);
        var at = (await team.ListAsync(w.SectionId))!.LastReset!.At;
        var (_, elsewhere) = await GymKit.GymAsync(h, "Another gym");
        foreach (var who in new[] { await GymKit.AccountAsync(h, "climber"), elsewhere, await GymKit.AccountAsync(h, "root", appAdmin: true) })
        {
            var service = SectionOpenEditingTests.As(h, who);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.UndoResetAsync(w.SectionId, at));
            Assert.Null((await service.ListAsync(w.SectionId))!.LastReset);
        }

        Assert.Empty((await team.ListAsync(w.SectionId))!.Boulders);
    }

    [Fact]
    public async Task WhatDoesNotFit_StaysInTheArchive_AndCanFollowLater()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var team = SectionOpenEditingTests.As(h, w.Moderator);
        var dated = (await team.AddAsync(w.SectionId, Red6A with { SetOn = new DateOnly(2026, 12, 1) })).Id;
        await team.ResetAsync(w.SectionId);
        await using (var db = h.CreateContext())
        {
            db.Boulders.AddRange(Enumerable.Range(1, SectionBoulderService.MaxStanding - 1)
                .Select(i => new Boulder { WallId = w.SectionId, Name = $"B{i}", CreatedByUserId = w.Moderator.Id }));
            await db.SaveChangesAsync();
        }

        var at = (await team.ListAsync(w.SectionId))!.LastReset!.At;
        Assert.Equal(new SectionBringBack(1, 1), await team.UndoResetAsync(w.SectionId, at));
        Assert.False((await team.GetAsync(dated))!.Boulder.IsArchived);
        Assert.Equal(new SectionBringBack(0, 1), await team.UndoResetAsync(w.SectionId, at));
        Assert.Equal(new SectionLastReset(at, 1), (await team.ListAsync(w.SectionId))!.LastReset);
    }

    /// <summary>The time in the log and the one at the boulders are compared, and of two taps at once one brings them back.</summary>
    [PostgresFact]
    [Trait("Db", "Postgres")]
    public async Task OnPostgres_TheResetIsFoundAgain_AndUndoneOnce()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var w = await SectionKit.WorldAsync(h);
        for (var i = 0; i < 9; i++)
        {
            await SectionKit.BoulderAsync(h, w);
        }

        var team = SectionOpenEditingTests.As(h, w.Moderator);
        await team.ResetAsync(w.SectionId);
        var reset = (await team.ListAsync(w.SectionId))!.LastReset!;
        Assert.Equal(10, reset.Boulders);
        var taps = await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
        {
            try
            {
                return (await SectionOpenEditingTests.As(h, w.Moderator).UndoResetAsync(w.SectionId, reset.At)).BroughtBack;
            }
            catch (UserFacingException ex) when (ex.Message == SectionBoulderService.NoResetMessage)
            {
                return 0;
            }
        }));

        Assert.Equal(new[] { 0, 0, 0, 10 }, taps.Order());
        Assert.Single(await SectionOpenEditingTests.LogAsync(h, w.GymId), e => e.Type == GymLogType.SectionResetUndone);
    }

    private static async Task RefusedAsync(SectionBoulderService team, Guid sectionId, DateTimeOffset at)
    {
        var refusal = await Assert.ThrowsAsync<UserFacingException>(() => team.UndoResetAsync(sectionId, at));
        Assert.Equal(SectionBoulderService.NoResetMessage, refusal.Message);
    }
}
