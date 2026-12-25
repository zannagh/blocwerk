// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Publishing a draft that removes sections, and the boulders' places after a publish.</summary>
public sealed class GymMapRemovalTests
{
    [Fact]
    public async Task ARemovedSection_IsClosed_AndItsBouldersGoToTheArchive_AsWithAReset()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await SectionKit.BoulderAsync(h, w);
        var slab = await SlabAsync(h, w);
        await GymMapKit.PublishAsync(h, w.Owner, w.GymId, On(GymMapKit.Section(w.SectionId), GymMapKit.Section(slab, x: 6)));

        var published = await GymMapKit.PublishAsync(h, w.Moderator, w.GymId, Without(w.SectionId, null, GymMapKit.Section(slab, x: 6)));

        Assert.True(published.Stored);
        Assert.False((await SectionKit.StoredAsync(h, w.SectionId)).IsActive);
        await using var db = h.CreateContext();
        var boulders = await db.Boulders.IgnoreQueryFilters().ToListAsync();
        var at = Assert.Single(boulders.Select(b => (b.IsArchived, b.ArchivedAt)).Distinct());
        Assert.True(at.IsArchived);
        var reset = await db.GymLog.SingleAsync(e => e.Type == GymLogType.SectionReset);
        Assert.Equal(("2 boulders in Cave", at.ArchivedAt), (reset.Details, (DateTimeOffset?)reset.Timestamp));
        Assert.True(await db.GymLog.AnyAsync(e => e.Type == GymLogType.SectionArchived && e.Details == "Cave" && e.ActorId == w.Moderator.Id));
        var version = await db.GymPlanVersions.SingleAsync(v => v.Number == 2);
        Assert.Equal("Cave", version.Summary);
        Assert.DoesNotContain("removed", version.Content, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TwoSectionsAtOnce_BothWithBoulders_OneMovedAndOneArchived(bool archivedFirst)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var slab = await SlabAsync(h, w);
        var barn = (await SectionKit.SectionsAs(h, w.Owner).AddAsync(w.GymId, "Barn")).Id;
        await FillAsync(h, w, slab, 2);
        List<GymMapRemoval> both = [new(slab, null), new(w.SectionId, barn)];

        var published = await GymMapKit.PublishAsync(
            h, w.Owner, w.GymId, On(GymMapKit.Section(barn)) with { Removed = archivedFirst ? both : [both[1], both[0]] });

        Assert.True(published.Stored);
        Assert.False((await SectionKit.StoredAsync(h, slab)).IsActive);
        Assert.False((await SectionKit.StoredAsync(h, w.SectionId)).IsActive);
        await using var db = h.CreateContext();
        var boulders = await db.Boulders.IgnoreQueryFilters().Select(b => new { b.Id, b.WallId, b.IsArchived }).ToListAsync();
        Assert.Equal((barn, false), boulders.Where(b => b.Id == w.BoulderId).Select(b => (b.WallId, b.IsArchived)).Single());
        Assert.Equal([(slab, true), (slab, true)], boulders.Where(b => b.Id != w.BoulderId).Select(b => (b.WallId, b.IsArchived)));
        Assert.Equal("2 boulders in Slab", (await db.GymLog.SingleAsync(e => e.Type == GymLogType.SectionReset)).Details);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ItsBoulders_GoToAnOpenOrANewSection_AndLoseTheirPlace(bool toNew)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var slab = toNew ? Guid.NewGuid() : await SlabAsync(h, w);
        await PlaceAsync(h, w.BoulderId, 7, 2);

        // The new one takes the name the removed one gives free.
        await GymMapKit.PublishAsync(h, w.Owner, w.GymId, Without(w.SectionId, slab, GymMapKit.Section(slab, toNew ? "Cave" : null, 6)));

        var target = (await GymMapKit.MapsAs(h, w.Owner).PublishedAsync(w.GymId))!.Floors[0].Sections[0].Id;
        await using var db = h.CreateContext();
        var boulder = await db.Boulders.IgnoreQueryFilters().SingleAsync();
        Assert.Equal((target, false, (double?)null, (double?)null), (boulder.WallId, boulder.IsArchived, boulder.PlanX, boulder.PlanY));
        Assert.False((await SectionKit.StoredAsync(h, w.SectionId)).IsActive);
        Assert.False(await db.GymLog.AnyAsync(e => e.Type == GymLogType.SectionReset));
    }

    [Fact]
    public async Task PlacesStay_WhenTheirSectionIsTakenOffTheMap_AndCountAgainAfterGoingBack()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await PlaceAsync(h, w.BoulderId, 2, 2);
        await GymMapKit.PublishAsync(h, w.Owner, w.GymId, On(GymMapKit.Section(w.SectionId)));
        var off = await GymMapKit.PublishAsync(h, w.Owner, w.GymId, On());
        var maps = GymMapKit.MapsAs(h, w.Owner);

        var restored = await maps.RestoreAsync(w.GymId, 1, off.Revision);
        await maps.PublishAsync(w.GymId, restored.Revision);

        await using var db = h.CreateContext();
        var boulder = await db.Boulders.IgnoreQueryFilters().SingleAsync();
        Assert.Equal((w.SectionId, 2, 2), (boulder.WallId, boulder.PlanX, boulder.PlanY));
        Assert.Single((await maps.PublishedAsync(w.GymId))!.Floors[0].Sections);
    }

    [Fact]
    public async Task ASectionOffTheMap_WithoutARemoval_StaysAsItIs()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await GymMapKit.PublishAsync(h, w.Owner, w.GymId, GymMapKit.Map(GymMapKit.Section(w.SectionId)));

        await GymMapKit.PublishAsync(h, w.Owner, w.GymId, GymMapKit.Map());

        Assert.True((await SectionKit.StoredAsync(h, w.SectionId)).IsActive);
        await using var db = h.CreateContext();
        Assert.False((await db.Boulders.IgnoreQueryFilters().SingleAsync()).IsArchived);
    }

    [Theory]
    [InlineData("another gym's section")]
    [InlineData("nobody's")]
    [InlineData("to another gym's section")]
    [InlineData("to nobody's")]
    [InlineData("on the map")]
    public async Task ARemovalThatIsNotTheGyms_IsRefused_WhenSaving(string what)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (otherId, other) = await GymKit.GymAsync(h, "Another gym");
        var theirs = (await SectionKit.SectionsAs(h, other).AddAsync(otherId, "Theirs")).Id;
        var map = what switch
        {
            "another gym's section" => Without(theirs, null),
            "nobody's" => Without(Guid.NewGuid(), null),
            "to another gym's section" => Without(w.SectionId, theirs),
            "to nobody's" => Without(w.SectionId, Guid.NewGuid()),
            _ => Without(w.SectionId, null, GymMapKit.Section(w.SectionId)),
        };

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => GymMapKit.MapsAs(h, w.Owner).SaveDraftAsync(w.GymId, map, 0));

        Assert.Equal(GymMapService.SectionMessage, refused.Message);
    }

    [Theory]
    [InlineData("closed target")]
    [InlineData("full target")]
    public async Task APublishThatCannotMoveTheBoulders_ChangesNothing(string what)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var slab = await SlabAsync(h, w);
        var saved = await GymMapKit.MapsAs(h, w.Owner).SaveDraftAsync(
            w.GymId, Without(w.SectionId, slab, GymMapKit.Section(Guid.NewGuid(), "New", 11)), 0);
        if (what == "closed target")
        {
            await SectionKit.SectionsAs(h, w.Owner).SetArchivedAsync(slab, true);
        }
        else
        {
            await FillAsync(h, w, slab, SectionBoulderService.MaxStanding);
        }

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => GymMapKit.MapsAs(h, w.Owner).PublishAsync(w.GymId, saved.Revision));

        Assert.Equal(what == "closed target" ? GymMapService.ClosedTargetMessage : GymMapService.TooManyBouldersMessage, refused.Message);
        Assert.True((await SectionKit.StoredAsync(h, w.SectionId)).IsActive);
        Assert.DoesNotContain("New", await GymMapKit.SectionNamesAsync(h, w.GymId));
        await using var db = h.CreateContext();
        Assert.Equal(w.SectionId, (await db.Boulders.IgnoreQueryFilters().SingleAsync(b => b.Id == w.BoulderId)).WallId);
    }

    [Fact]
    public async Task ATargetWithRoomForExactlyThem_TakesThem()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var slab = await SlabAsync(h, w);
        await FillAsync(h, w, slab, SectionBoulderService.MaxStanding - 1);

        var published = await GymMapKit.PublishAsync(h, w.Owner, w.GymId, Without(w.SectionId, slab));

        Assert.True(published.Stored);
    }

    [Fact]
    public async Task ARemovalOfASectionClosedMeanwhile_IsDropped_AndItsBouldersStay()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var maps = GymMapKit.MapsAs(h, w.Owner);
        var saved = await maps.SaveDraftAsync(w.GymId, Without(w.SectionId, null), 0);
        await SectionKit.SectionsAs(h, w.Owner).SetArchivedAsync(w.SectionId, true);

        var draft = await maps.DraftAsync(w.GymId);
        await maps.PublishAsync(w.GymId, saved.Revision);

        Assert.Null(draft.Document.Removed);
        await using var db = h.CreateContext();
        Assert.False((await db.Boulders.IgnoreQueryFilters().SingleAsync()).IsArchived);
    }

    [Fact]
    public async Task ADraftKeepsItsRemovals_AndRestoringAVersionDropsThem()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var first = await GymMapKit.PublishAsync(h, w.Owner, w.GymId, GymMapKit.Map());
        var maps = GymMapKit.MapsAs(h, w.Owner);
        var floor = (await maps.DraftAsync(w.GymId)).Document.Floors[0];
        var saved = await maps.SaveDraftAsync(w.GymId, new([floor], [new(w.SectionId, null)]), first.Revision);

        var draft = await maps.DraftAsync(w.GymId);
        await maps.RestoreAsync(w.GymId, 1, saved.Revision);

        Assert.Equal((true, new GymMapRemoval(w.SectionId, null)), (draft.Differs, Assert.Single(draft.Document.Removed!)));
        Assert.Null((await maps.DraftAsync(w.GymId)).Document.Removed);
        Assert.True((await SectionKit.StoredAsync(h, w.SectionId)).IsActive);
    }

    private static readonly GymMapFloor Ground = GymMapKit.Floor();

    private static GymMapDocument On(params GymMapSection[] sections) => new([Ground with { Sections = sections }]);

    private static GymMapDocument Without(Guid removed, Guid? moveTo, params GymMapSection[] sections) =>
        On(sections) with { Removed = [new(removed, moveTo)] };

    private static async Task<Guid> SlabAsync(WallTestHarness h, SectionWorld w) =>
        (await SectionKit.SectionsAs(h, w.Owner).AddAsync(w.GymId, "Slab")).Id;

    private static async Task PlaceAsync(WallTestHarness h, Guid boulderId, double x, double y)
    {
        await using var db = h.CreateContext();
        var boulder = await db.Boulders.IgnoreQueryFilters().SingleAsync(b => b.Id == boulderId);
        (boulder.PlanX, boulder.PlanY) = (x, y);
        await db.SaveChangesAsync();
    }

    private static async Task FillAsync(WallTestHarness h, SectionWorld w, Guid sectionId, int count)
    {
        await using var db = h.CreateContext();
        db.Boulders.AddRange(Enumerable.Range(0, count).Select(i => new Boulder { WallId = sectionId, Name = "B" + i, CreatedByUserId = w.Owner.Id }));
        await db.SaveChangesAsync();
    }
}
