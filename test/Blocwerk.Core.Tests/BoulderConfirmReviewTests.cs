// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.State;
using Microsoft.EntityFrameworkCore;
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

    [Theory]
    [InlineData(true, "?review=true")]
    [InlineData(false, "")]
    public void ThePencil_OpensTheEditorAsAReview_OnlyWhenMarked(bool needsReview, string query)
    {
        var (wall, boulder) = (Guid.NewGuid(), Guid.NewGuid());

        Assert.Equal($"/walls/{wall}/boulders/{boulder}/revise{query}", BoulderReviseLink.For(wall, boulder, needsReview));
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
