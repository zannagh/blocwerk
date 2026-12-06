// <copyright file="GoneArchivesTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Enums;
using Blocwerk.Core.Refresh.Review;
using Blocwerk.Web.Components.Shared.Refresh.Review;
using Blocwerk.Web.State;

namespace Blocwerk.Core.Tests.Refresh;

/// <summary>
/// "Gone" on a hold says how many boulders go to the archive, and the archive lists the latest archived first so they
/// are easy to find and revise back.
/// </summary>
public class GoneArchivesTests
{
    [Theory]
    [InlineData(0, "Gone")]
    [InlineData(1, "Gone (1 boulder goes to the archive)")]
    [InlineData(2, "Gone (2 boulders go to the archive)")]
    public void TheGoneAnswer_SaysHowManyBouldersGoToTheArchive(int boulders, string label)
    {
        var item = new ReviewItem(
            "k-x", ReviewGroup.NotFound, null, Guid.NewGuid(), null, "wood", Enumerable.Range(0, boulders).Select(i => $"B{i}").ToList(),
            null, null, [ReviewAnswer.StillThere, ReviewAnswer.Gone], ReviewAnswer.StillThere, null, null, false);

        Assert.Equal(label, ReviewCopy.Answer(item, ReviewAnswer.Gone));
    }

    [Fact]
    public void TheArchive_ListsTheLatestArchivedFirst_ThenUnrecordedOnesByGeneration_KeepingTheChosenSortAmongEquals()
    {
        var (early, late) = (DateTimeOffset.UtcNow.AddDays(-3), DateTimeOffset.UtcNow);
        (string Name, DateTimeOffset? At, int Generation)[] rows =
            [("A old", null, 3), ("B early", early, 7), ("C late", late, 7), ("D old", null, 5), ("E late", late, 2)];

        Assert.Equal(
            ["C late", "E late", "B early", "D old", "A old"],
            ArchiveOrder.LatestFirst(rows, r => r.At, r => r.Generation).Select(r => r.Name));
    }

    [Fact]
    public async Task ArchivingByHand_RecordsWhen_AndRestoringClearsIt()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        var boulder = await h.BoulderService.CreateBoulderAsync(h.WallId, "Old one", null, [new Services.BoulderHoldInput(holds[0].Id)]);
        await using (var db = h.CreateContext())
        {
            (await db.Boulders.FindAsync(boulder.Id))!.IsHistoric = true;
            await db.SaveChangesAsync();
        }

        await h.BoulderService.ArchiveBoulderAsync(boulder.Id);
        Assert.NotNull((await StoredAsync(h, boulder.Id)).ArchivedAt);
        await h.BoulderService.UnarchiveBoulderAsync(boulder.Id);
        Assert.Null((await StoredAsync(h, boulder.Id)).ArchivedAt);
    }

    private static async Task<Entities.Boulder> StoredAsync(WallTestHarness h, Guid id)
    {
        await using var db = h.CreateContext();
        return await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleAsync(db.Boulders, b => b.Id == id);
    }
}
