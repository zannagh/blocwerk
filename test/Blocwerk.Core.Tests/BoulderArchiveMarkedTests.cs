// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.State;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A boulder an update left for review can go to the archive, as its notice offers; any other live boulder cannot. It
/// comes back with its mark, and revising it while it is archived never fails on the sign-off.
/// </summary>
public class BoulderArchiveMarkedTests
{
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public async Task TheService_ArchivesExactlyWhatTheButtonsRuleAllows(bool historic, bool marked, bool draft)
    {
        using var h = new WallTestHarness();
        var id = await BoulderAsync(h, historic, marked, draft);
        var allowed = BoulderArchiving.Allows(historic, marked, draft);

        var refusal = await Record.ExceptionAsync(() => h.BoulderService.ArchiveBoulderAsync(id));

        Assert.Equal(allowed, refusal is null);
        Assert.Equal(allowed ? null : BoulderArchiving.RefusedMessage, (refusal as UserFacingException)?.Message);
        Assert.Equal(allowed, (await ReadAsync(h, id)).IsArchived);
    }

    [Theory]
    [InlineData(false, true, false, true)]
    [InlineData(true, false, false, true)]
    [InlineData(false, false, false, false)]
    [InlineData(false, true, true, false)]
    public void OnlyAHistoricOrAPublishedMarkedBoulder_CanBeArchived(bool historic, bool marked, bool draft, bool expected) =>
        Assert.Equal(expected, BoulderArchiving.Allows(historic, marked, draft));

    [Fact]
    public async Task Restore_BringsItBack_WithItsReviewMark()
    {
        using var h = new WallTestHarness();
        var id = await BoulderAsync(h, historic: false, marked: true, draft: false);
        await h.BoulderService.ArchiveBoulderAsync(id);
        var archived = await ReadAsync(h, id);
        Assert.Equal((true, true, false), (archived.NeedsReview, archived.ArchivedAt is not null, archived.ArchivedByUpdate));

        await h.BoulderService.UnarchiveBoulderAsync(id);

        var restored = await ReadAsync(h, id);
        Assert.Equal((false, true, false), (restored.IsArchived, restored.NeedsReview, restored.IsHistoric));
        await h.BoulderService.ConfirmReviewAsync(id);
        Assert.False((await ReadAsync(h, id)).NeedsReview);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AReviewSavedWhileItIsArchived_GoesThrough_AndLeavesItArchived(bool holdsEdited)
    {
        using var h = new WallTestHarness();
        var id = await BoulderAsync(h, historic: false, marked: true, draft: false);
        await h.BoulderService.ArchiveBoulderAsync(id);
        var stored = await ReadAsync(h, id);
        var other = await OtherHoldAsync(h, id);

        // As the full editor saves it: the holds only when they were edited, then the sign-off only where it is allowed.
        await h.BoulderService.ReviseBoulderAsync(id, holdsEdited ? [new BoulderHoldInput(other)] : null, name: "Marked", grade: "6B");
        if (BoulderReviseRules.ConfirmsReviewAfterSave(reviewConfirmed: true, holdsEdited, stored.IsArchived))
        {
            await h.BoulderService.ConfirmReviewAsync(id);
        }

        var saved = await ReadAsync(h, id);
        Assert.Equal(("6B", true, !holdsEdited), (saved.Grade, saved.IsArchived, saved.NeedsReview));
    }

    [Fact]
    public async Task AMemberWhoMayNotManageIt_CannotArchiveIt_ASetterCan()
    {
        using var h = new WallTestHarness();
        var id = await BoulderAsync(h, historic: false, marked: true, draft: false);
        var setter = await h.AddMemberAsync("setter@test", WallRole.Member);
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        await using (var db = h.CreateContext())
        {
            db.BoulderSetters.Add(new BoulderSetter { BoulderId = id, UserId = setter.Id });
            await db.SaveChangesAsync();
        }

        h.ActingUser = member;
        await Assert.ThrowsAsync<UserFacingException>(() => h.BoulderService.ArchiveBoulderAsync(id));
        Assert.False((await ReadAsync(h, id)).IsArchived);
        h.ActingUser = setter;
        await h.BoulderService.ArchiveBoulderAsync(id);
        Assert.True((await ReadAsync(h, id)).IsArchived);
    }

    private static async Task<Guid> BoulderAsync(WallTestHarness h, bool historic, bool marked, bool draft)
    {
        var holds = await h.SeedWallAsync(holdCount: 2);
        var boulder = await h.BoulderService.CreateBoulderAsync(h.WallId, "Marked", "6A", [new BoulderHoldInput(holds[0].Id)], isDraft: draft);
        await using var db = h.CreateContext();
        await db.Boulders.Where(b => b.Id == boulder.Id)
            .ExecuteUpdateAsync(u => u.SetProperty(b => b.NeedsReview, marked).SetProperty(b => b.IsHistoric, historic));
        return boulder.Id;
    }

    private static async Task<Guid> OtherHoldAsync(WallTestHarness h, Guid boulderId)
    {
        await using var db = h.CreateContext();
        return await db.Holds.Where(x => !db.BoulderHolds.Any(b => b.BoulderId == boulderId && b.HoldId == x.Id)).Select(x => x.Id).FirstAsync();
    }

    private static async Task<Boulder> ReadAsync(WallTestHarness h, Guid id)
    {
        await using var db = h.CreateContext();
        return await db.Boulders.AsNoTracking().SingleAsync(b => b.Id == id);
    }
}
