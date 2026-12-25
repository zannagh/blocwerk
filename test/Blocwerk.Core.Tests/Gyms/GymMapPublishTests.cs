// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What publishing a map does to the gym's sections.</summary>
public sealed class GymMapPublishTests
{
    [Fact]
    public async Task Publishing_CreatesAndRenamesSections_AndStoresTheVersionWithoutNames()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var fromBrowser = Guid.NewGuid();

        var published = await GymMapKit.PublishAsync(
            h, w.Moderator, w.GymId, GymMapKit.Map(GymMapKit.Section(w.SectionId, "Big cave"), GymMapKit.Section(fromBrowser, "Slab", 6)));

        Assert.Equal((true, 1), (published.Stored, published.Number));
        var added = (await GymMapKit.MapsAs(h, w.Owner).PublishedAsync(w.GymId))!.Floors[0].Sections[1].Id;
        Assert.NotEqual(fromBrowser, added);
        var stored = await SectionKit.StoredAsync(h, added);
        Assert.Equal((WallKind.Section, w.GymId, w.Owner.Id, true, "Slab"), (stored.Kind, stored.GymId, stored.OwnerId, stored.UnderMaintenance, stored.Name));
        Assert.Equal(["Big cave", "Slab"], await GymMapKit.SectionNamesAsync(h, w.GymId));
        await using var db = h.CreateContext();
        var version = await db.GymPlanVersions.SingleAsync();
        Assert.DoesNotContain("\"name\":\"Slab\"", version.Content, StringComparison.Ordinal);
        Assert.Equal(("Floor “Ground floor”, Big cave, Slab", w.Moderator.Id), (version.Summary, version.PublishedById));
        Assert.Equal(
            [(GymLogType.SectionRenamed, "Big cave"), (GymLogType.SectionAdded, "Slab"), (GymLogType.MapPublished, "version 1")],
            (await db.GymLog.Where(e => e.Type == GymLogType.SectionRenamed || e.Type == GymLogType.MapPublished || e.Details == "Slab")
                .ToListAsync()).OrderBy(e => e.Timestamp).Select(e => (e.Type, e.Details!)));
        var read = await GymMapKit.MapsAs(h, w.Owner).PublishedAsync(w.GymId);
        Assert.Equal(["Big cave", "Slab"], read!.Floors[0].Sections.Select(s => s.Name));
        var draft = await GymMapKit.MapsAs(h, w.Owner).DraftAsync(w.GymId);
        Assert.Equal((false, 1, 2), (draft.Differs, draft.PublishedNumber, draft.Sections.Count));
        var nothing = await Assert.ThrowsAsync<UserFacingException>(() => GymMapKit.MapsAs(h, w.Owner).PublishAsync(w.GymId, draft.Revision));
        Assert.Equal(GymMapService.NothingChangedMessage, nothing.Message);
    }

    [Fact]
    public async Task TwoSections_SwapTheirNames_InOnePublish()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var slab = await SectionKit.SectionsAs(h, w.Owner).AddAsync(w.GymId, "Slab");

        await GymMapKit.PublishAsync(h, w.Owner, w.GymId, GymMapKit.Map(GymMapKit.Section(w.SectionId, "Slab"), GymMapKit.Section(slab.Id, "Cave", 6)));

        Assert.Equal("Slab", (await SectionKit.StoredAsync(h, w.SectionId)).Name);
        Assert.Equal("Cave", (await SectionKit.StoredAsync(h, slab.Id)).Name);
    }

    [Theory]
    [InlineData("a wall")]
    [InlineData("another gym's section")]
    [InlineData("a name taken")]
    [InlineData("a new one without a name")]
    public async Task ARefusedPublish_ChangesNothing(string what)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var w = await SectionKit.WorldAsync(h);
        var (otherId, other) = await GymKit.GymAsync(h, "Another gym");
        var theirs = await SectionKit.SectionsAs(h, other).AddAsync(otherId, "Theirs");
        await GymKit.PutWallIntoAsync(h, w.GymId);
        var (entry, message) = what switch
        {
            "a wall" => (GymMapKit.Section(h.WallId, "Mine", 11), GymMapService.SectionMessage),
            "another gym's section" => (GymMapKit.Section(theirs.Id, "Mine", 11), GymMapService.SectionMessage),
            "a name taken" => (GymMapKit.Section(Guid.NewGuid(), "BIG CAVE", 11), GymSectionService.SameNameMessage),
            _ => (GymMapKit.Section(Guid.NewGuid(), null, 11), GymSectionService.NameMessage),
        };
        var before = await NamesAsync(h);

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => GymMapKit.PublishAsync(
            h, w.Owner, w.GymId, GymMapKit.Map(GymMapKit.Section(w.SectionId, "Big cave"), GymMapKit.Section(Guid.NewGuid(), "Slab", 6), entry)));

        Assert.Equal(message, refused.Message);
        await AssertNothingPublishedAsync(h, w.GymId, before);
    }

    [Fact]
    public async Task OverTheLimitOfSections_NothingIsCreated()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await using (var db = h.CreateContext())
        {
            for (var i = 2; i < GymSectionService.MaxPerGym; i++)
            {
                db.Walls.Add(new Entities.Wall { Name = "S" + i, Kind = WallKind.Section, GymId = w.GymId, OwnerId = w.Owner.Id, UnderMaintenance = true, IsActive = false });
            }

            await db.SaveChangesAsync();
        }

        var before = await NamesAsync(h);

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => GymMapKit.PublishAsync(
            h, w.Owner, w.GymId, GymMapKit.Map(GymMapKit.Section(Guid.NewGuid(), "One"), GymMapKit.Section(Guid.NewGuid(), "Two", 6))));

        Assert.Equal(GymSectionService.LimitMessage, refused.Message);
        await AssertNothingPublishedAsync(h, w.GymId, before);
    }

    private static async Task<List<string>> NamesAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return await db.Walls.IgnoreQueryFilters().Select(w => w.Name).OrderBy(n => n).ToListAsync();
    }

    private static async Task AssertNothingPublishedAsync(WallTestHarness h, Guid gymId, List<string> names)
    {
        Assert.Equal(names, await NamesAsync(h));
        await using var db = h.CreateContext();
        Assert.False(await db.GymPlanVersions.AnyAsync());
        Assert.False(await db.GymLog.AnyAsync(e => e.Type == GymLogType.MapPublished || e.Type == GymLogType.SectionRenamed));
        var plan = await GymMapKit.PlanAsync(h, gymId);
        Assert.Equal((1, null), (plan.Revision, plan.PublishedNumber));
        Assert.NotNull(plan.Draft);
    }
}
