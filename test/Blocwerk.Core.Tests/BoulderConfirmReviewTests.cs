// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.State;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A boulder marked for review without a moved hold has no move notice to act on: the plain notice signs it off as it is,
/// and the pencil opens the editor as a review so an unchanged save clears the mark too.
/// </summary>
public class BoulderConfirmReviewTests
{
    [Fact]
    public async Task ConfirmReview_ClearsTheMark_AndLeavesTheHolds()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 2);
        var boulder = await MarkedAsync(h, holds[0].Id);

        await h.BoulderService.ConfirmReviewAsync(boulder.Id);

        await using var check = h.CreateContext();
        var saved = await check.Boulders.Include(b => b.BoulderHolds).FirstAsync(b => b.Id == boulder.Id);
        Assert.False(saved.NeedsReview);
        Assert.Equal(holds[0].Id, Assert.Single(saved.BoulderHolds).HoldId);
    }

    [Fact]
    public async Task ConfirmReview_ByAMemberWhoMayNotManageIt_IsRefused_AndTheMarkStays()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        var boulder = await MarkedAsync(h, holds[0].Id);
        var member = new User { Identifier = "member@test", DisplayName = "member" };
        await using (var db = h.CreateContext())
        {
            db.Users.Add(member);
            db.WallMembers.Add(new WallMember { WallId = h.WallId, UserId = member.Id, Role = WallRole.Member });
            await db.SaveChangesAsync();
        }

        h.CurrentUser.GetCurrentUserAsync().Returns(_ => Task.FromResult(member));

        await Assert.ThrowsAsync<InvalidOperationException>(() => h.BoulderService.ConfirmReviewAsync(boulder.Id));
        await using var check = h.CreateContext();
        Assert.True((await check.Boulders.FirstAsync(b => b.Id == boulder.Id)).NeedsReview);
    }

    [Fact]
    public async Task AReviewSavedWithAGradeFix_KeepsAHoldWithNoCurrentSuccessor_AndSignsTheBoulderOff()
    {
        // The editor opened as a review (the pencil on a marked boulder), only the grade changed: the editor sends no
        // holds (BoulderReviseRules.ReplacesHolds is false with an unchanged selection) and confirms the review after.
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1, generation: 2);
        var boulder = await MarkedAsync(h, holds[0].Id);
        var gone = await OldHoldOnBoulderAsync(h, boulder.Id);

        Assert.False(BoulderReviseRules.ReplacesHolds(isDraft: false, isHistoric: false, holdsEdited: false));
        await h.BoulderService.ReviseBoulderAsync(boulder.Id, null, name: "Marked", grade: "6B");
        Assert.True(BoulderReviseRules.ConfirmsReviewAfterSave(reviewConfirmed: true, replacesHolds: false, isArchived: false));
        await h.BoulderService.ConfirmReviewAsync(boulder.Id);

        await using var check = h.CreateContext();
        var saved = await check.Boulders.Include(b => b.BoulderHolds).FirstAsync(b => b.Id == boulder.Id);
        Assert.Equal(("6B", false), (saved.Grade, saved.NeedsReview));
        Assert.Equal(new[] { holds[0].Id, gone }.Order(), saved.BoulderHolds.Select(bh => bh.HoldId).Order());
    }

    [Fact]
    public async Task ConfirmReview_IsJournalled_InABatchTheWallExportPicksUp()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        var boulder = await MarkedAsync(h, holds[0].Id);
        var journal = new ChangeJournal();
        var service = new BoulderService(
            new JournallingDbContextFactory(h.DbContextFactory.ConnectionString, journal), h.CurrentUser, h.ActivityLog, NullLogger<BoulderService>.Instance);

        await service.ConfirmReviewAsync(boulder.Id);

        await using var db = h.CreateContext();
        var entry = await db.ChangeJournalEntries.SingleAsync(e => e.EntityType == nameof(Boulder));
        Assert.Contains(boulder.Id.ToString(), entry.KeyJson);
        Assert.Contains("\"NeedsReview\":false", entry.AfterJson);
        var batches = await ChangeJournalBatchSelection.ForWallAsync(db, h.WallId, includeUnscoped: true, null, null, default);
        Assert.Contains(batches, b => b.Id == entry.BatchId);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ConfirmReview_OfAHistoricOrArchivedBoulder_IsRefused(bool historic, bool archived)
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        var boulder = await MarkedAsync(h, holds[0].Id);
        await using (var db = h.CreateContext())
        {
            var row = await db.Boulders.FirstAsync(b => b.Id == boulder.Id);
            (row.IsHistoric, row.IsArchived) = (historic || archived, archived);
            await db.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() => h.BoulderService.ConfirmReviewAsync(boulder.Id));
        await using var check = h.CreateContext();
        Assert.True((await check.Boulders.FirstAsync(b => b.Id == boulder.Id)).NeedsReview);
    }

    [Fact]
    public async Task AReviewSaveOfAnArchivedBoulder_StoresTheGrade_AndDoesNotSignItOff()
    {
        // Archived but not historic, still marked: the editor opened as a review saves the metadata and skips the
        // confirm, which would refuse an archived boulder after the save had gone through.
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        var boulder = await MarkedAsync(h, holds[0].Id);
        await using (var db = h.CreateContext())
        {
            (await db.Boulders.FirstAsync(b => b.Id == boulder.Id)).IsArchived = true;
            await db.SaveChangesAsync();
        }

        await h.BoulderService.ReviseBoulderAsync(boulder.Id, null, name: "Marked", grade: "6B");

        Assert.False(BoulderReviseRules.ConfirmsReviewAfterSave(reviewConfirmed: true, replacesHolds: false, isArchived: true));
        await using var check = h.CreateContext();
        var saved = await check.Boulders.FirstAsync(b => b.Id == boulder.Id);
        Assert.Equal(("6B", true), (saved.Grade, saved.NeedsReview));
    }

    [Theory]
    [InlineData(true, 0, null, true)]
    [InlineData(true, 0, "share-token", false)]
    [InlineData(true, 2, null, false)]
    [InlineData(false, 0, null, false)]
    public void ThePlainNotice_ShowsForAMarkedBoulderWithoutMoves_NeverOnAShareLink(bool needsReview, int moves, string? token, bool expected) =>
        Assert.Equal(expected, BoulderReviseRules.ShowsPlainReviewNotice(needsReview, moves, token));

    [Theory]
    [InlineData(true, "?review=true")]
    [InlineData(false, "")]
    public void ThePencil_OpensTheEditorAsAReview_OnlyWhenMarked(bool needsReview, string query)
    {
        var (wall, boulder) = (Guid.NewGuid(), Guid.NewGuid());

        Assert.Equal($"/walls/{wall}/boulders/{boulder}/revise{query}", BoulderReviseLink.For(wall, boulder, needsReview));
    }

    /// <summary>Adds to the boulder a hold of an older generation that nothing carried (no current successor).</summary>
    private static async Task<Guid> OldHoldOnBoulderAsync(WallTestHarness h, Guid boulderId)
    {
        await using var db = h.CreateContext();
        var old = new Hold { WallId = h.WallId, X = 0.7, Y = 0.7, Radius = 0.02, Generation = 1 };
        db.Holds.Add(old);
        db.BoulderHolds.Add(new BoulderHold { BoulderId = boulderId, HoldId = old.Id });
        await db.SaveChangesAsync();
        return old.Id;
    }

    private static async Task<Boulder> MarkedAsync(WallTestHarness h, Guid holdId)
    {
        var boulder = await h.BoulderService.CreateBoulderAsync(h.WallId, "Marked", "6A", [new BoulderHoldInput(holdId)]);
        await using var db = h.CreateContext();
        var row = await db.Boulders.FirstAsync(b => b.Id == boulder.Id);
        row.NeedsReview = true;
        await db.SaveChangesAsync();
        return boulder;
    }
}
