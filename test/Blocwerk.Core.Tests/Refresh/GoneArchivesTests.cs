// <copyright file="GoneArchivesTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Client.Store;
using Blocwerk.Client.Views;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Refresh.Review;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared.Refresh.Review;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.OfflineClientViews.ViewWorld;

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
        var boulder = await h.BoulderService.CreateBoulderAsync(h.WallId, "Old one", null, [new BoulderHoldInput(holds[0].Id)]);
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

    [Fact]
    public async Task ABoulderArchivedByHand_StaysInTheArchive_WhenItsHoldsAreRevised()
    {
        // Only a boulder an update put in the archive comes back with a revision; a person's archive stays.
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 2);
        var boulder = await h.BoulderService.CreateBoulderAsync(h.WallId, "Old one", null, [new BoulderHoldInput(holds[0].Id)]);
        await using (var db = h.CreateContext())
        {
            (await db.Boulders.FindAsync(boulder.Id))!.IsHistoric = true;
            await db.SaveChangesAsync();
        }

        await h.BoulderService.ArchiveBoulderAsync(boulder.Id);
        var archivedAt = (await StoredAsync(h, boulder.Id)).ArchivedAt;
        await h.BoulderService.ReviseBoulderAsync(boulder.Id, [new BoulderHoldInput(holds[1].Id)], name: "Old one");

        var revised = await StoredAsync(h, boulder.Id);
        Assert.Equal((false, true, archivedAt, false), (revised.IsHistoric, revised.IsArchived, revised.ArchivedAt, revised.ArchivedByUpdate));
    }

    [Fact]
    public async Task ABoulderAnUpdateArchived_ComesOutOfTheArchive_WhenItsHoldsAreRevised()
    {
        // A "gone" hold froze and archived it (ArchivedByUpdate): the revision onto the current holds brings it back live.
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 2);
        var boulder = await h.BoulderService.CreateBoulderAsync(h.WallId, "Old one", null, [new BoulderHoldInput(holds[0].Id)]);
        await using (var db = h.CreateContext())
        {
            var row = (await db.Boulders.FindAsync(boulder.Id))!;
            (row.IsHistoric, row.IsArchived, row.ArchivedAt, row.ArchivedByUpdate) = (true, true, DateTimeOffset.UtcNow, true);
            await db.SaveChangesAsync();
        }

        await h.BoulderService.ReviseBoulderAsync(boulder.Id, [new BoulderHoldInput(holds[1].Id)], name: "Old one");

        var revised = await StoredAsync(h, boulder.Id);
        Assert.Equal((false, false, (DateTimeOffset?)null, false), (revised.IsHistoric, revised.IsArchived, revised.ArchivedAt, revised.ArchivedByUpdate));
    }

    [Fact]
    public async Task TheBouldersDocument_CarriesWhenAnArchivedBoulderWasArchived_AndNothingForALiveOne()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 1);
        var archived = await h.BoulderService.CreateBoulderAsync(h.WallId, "Archived", null, [new BoulderHoldInput(holds[0].Id)]);
        await h.BoulderService.CreateBoulderAsync(h.WallId, "Live", null, [new BoulderHoldInput(holds[0].Id)]);
        await using (var db = h.CreateContext())
        {
            (await db.Boulders.FindAsync(archived.Id))!.IsHistoric = true;
            await db.SaveChangesAsync();
        }

        await h.BoulderService.ArchiveBoulderAsync(archived.Id);

        await using var read = h.CreateContext();
        var built = await BouldersDocumentBuilder.BuildAsync(read, h.WallId, DocumentAudience.Members, default);
        var byName = built!.Value.Document.Boulders.ToDictionary(b => b.Name);
        Assert.NotNull(byName["Archived"].ArchivedAt);
        Assert.Null(byName["Live"].ArchivedAt);
    }

    [Fact]
    public void TheOfflineArchive_ListsTheLatestArchivedFirst_AsTheServersPage()
    {
        var now = DateTimeOffset.UtcNow;
        IReadOnlyList<Contracts.Documents.BouldersDocumentBoulder> boulders =
        [
            CrimpLine() with { Id = Guid.NewGuid(), Name = "Unrecorded", IsHistoric = true, IsArchived = true, ArchivedAt = null },
            CrimpLine() with { Id = Guid.NewGuid(), Name = "Earlier", IsHistoric = true, IsArchived = true, ArchivedAt = now.AddDays(-2) },
            CrimpLine() with { Id = Guid.NewGuid(), Name = "Latest", IsHistoric = true, IsArchived = true, ArchivedAt = now },
        ];

        var (_, archive) = BoulderList.Apply(boulders, MineMarks.None, new BoulderFilter());

        Assert.Equal(["Latest", "Earlier", "Unrecorded"], archive.Select(b => b.Name));
    }

    private static async Task<Entities.Boulder> StoredAsync(WallTestHarness h, Guid id)
    {
        await using var db = h.CreateContext();
        return await db.Boulders.SingleAsync(b => b.Id == id);
    }
}
