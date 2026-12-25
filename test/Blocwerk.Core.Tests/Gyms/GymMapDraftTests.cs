// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The shared draft, the versions, and what stays of a person in them.</summary>
public sealed class GymMapDraftTests
{
    [Fact]
    public async Task AStaleRevision_StoresNothing_AndSaysWhoWasThere()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var mine = GymMapKit.MapsAs(h, w.Owner);
        var start = await mine.DraftAsync(w.GymId);
        Assert.Equal((0, false, null, "Ground floor"), (start.Revision, start.Differs, start.ChangedBy, start.Document.Floors[0].Name));
        var theirs = await GymMapKit.MapsAs(h, w.Moderator).SaveDraftAsync(w.GymId, GymMapKit.Map(GymMapKit.Section(w.SectionId, "Cave")), 0);

        var refused = await mine.SaveDraftAsync(w.GymId, GymMapKit.Map(), 0);

        Assert.Equal((false, 1, "moderator", theirs.ChangedAt), (refused.Stored, refused.Revision, refused.ChangedBy, refused.ChangedAt));
        Assert.False((await mine.DiscardDraftAsync(w.GymId, 0)).Stored);
        Assert.False((await mine.PublishAsync(w.GymId, 0)).Stored);
        var draft = await mine.DraftAsync(w.GymId);
        var section = Assert.Single(draft.Document.Floors[0].Sections);
        Assert.Equal((w.SectionId, null, true), (section.Id, section.Name, draft.Differs));
        Assert.Equal([new GymMapOpenSection(w.SectionId, "Cave", 1)], draft.Sections);
    }

    [Fact]
    public async Task TheLastChange_NamesThePerson_WhichPublishingLeaves()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await GymMapKit.PublishAsync(h, w.Owner, w.GymId, GymMapKit.Map(GymMapKit.Section(w.SectionId)));
        var theirs = GymMapKit.MapsAs(h, w.Moderator);
        var saved = await theirs.SaveDraftAsync(w.GymId, GymMapKit.Map(), 2);
        Assert.Equal(w.Moderator.Id, (await GymMapKit.PlanAsync(h, w.GymId)).DraftById);
        var discarded = await GymMapKit.MapsAs(h, w.Owner).DiscardDraftAsync(w.GymId, saved.Revision);
        Assert.Equal((w.Owner.Id, null), ((await GymMapKit.PlanAsync(h, w.GymId)).DraftById, (await GymMapKit.PlanAsync(h, w.GymId)).Draft));
        var restored = await theirs.RestoreAsync(w.GymId, 1, discarded.Revision);
        saved = await theirs.SaveDraftAsync(w.GymId, GymMapKit.Map(), restored.Revision);

        await GymMapKit.MapsAs(h, w.Owner).PublishAsync(w.GymId, saved.Revision);

        var plan = await GymMapKit.PlanAsync(h, w.GymId);
        Assert.Equal((w.Moderator.Id, saved.ChangedAt), (plan.DraftById!.Value, plan.DraftAt));
        var refused = await theirs.SaveDraftAsync(w.GymId, GymMapKit.Map(), saved.Revision);
        Assert.Equal((false, w.Owner.DisplayName), (refused.Stored, refused.ChangedBy));
    }

    [Theory]
    [InlineData(false, "Mo")]
    [InlineData(true, PlaceholderIdentity.DisplayName)]
    public async Task APerson_IsShownAsInTheListOfTheGymsPeople(bool hidden, string shown)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await using (var db = h.CreateContext())
        {
            (await db.Users.SingleAsync(u => u.Id == w.Moderator.Id)).CustomDisplayName = "Mo";
            await db.SaveChangesAsync();
        }

        await GymMapKit.PublishAsync(h, w.Moderator, w.GymId, GymMapKit.Map(GymMapKit.Section(w.SectionId)));
        h.DbContextFactory.HiddenAccountIds = hidden ? [w.Moderator.Id] : [];
        var maps = GymMapKit.MapsAs(h, w.Owner);

        Assert.Equal(shown, (await maps.DraftAsync(w.GymId)).ChangedBy);
        Assert.Equal(shown, (await maps.SaveDraftAsync(w.GymId, GymMapKit.Map(), 0)).ChangedBy);
        Assert.Equal(shown, Assert.Single(await maps.VersionsAsync(w.GymId)).By);
    }

    [Fact]
    public async Task SomebodyWithoutARoleNow_IsStored_ButNeverNamed()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await GymMapKit.PublishAsync(h, w.Moderator, w.GymId, GymMapKit.Map(GymMapKit.Section(w.SectionId)));
        await using (var db = h.CreateContext())
        {
            db.GymMembers.Remove(await db.GymMembers.SingleAsync(m => m.UserId == w.Moderator.Id));
            await db.SaveChangesAsync();
        }

        var maps = GymMapKit.MapsAs(h, w.Owner);

        Assert.Null((await maps.DraftAsync(w.GymId)).ChangedBy);
        Assert.Null((await maps.SaveDraftAsync(w.GymId, GymMapKit.Map(), 0)).ChangedBy);
        Assert.Null(Assert.Single(await maps.VersionsAsync(w.GymId)).By);
        var plan = await GymMapKit.PlanAsync(h, w.GymId);
        Assert.Equal(w.Moderator.Id, plan.DraftById);
    }

    [Fact]
    public async Task OnlyFiftyVersionsAreKept_AndRestoringOneChangesNothingForClimbers()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var maps = GymMapKit.MapsAs(h, w.Owner);
        for (var i = 1; i <= GymMapService.MaxVersions + 1; i++)
        {
            var who = i == 1 ? w.Moderator : w.Owner;
            await GymMapKit.PublishAsync(h, who, w.GymId, new([new(Guid.NewGuid(), "Floor " + i, 20, 20, null, [], [], [])]));
        }

        var versions = await maps.VersionsAsync(w.GymId);

        Assert.Equal(Enumerable.Range(2, 50).Reverse(), versions.Select(v => v.Number));
        Assert.Equal([51], versions.Where(v => v.Current).Select(v => v.Number));
        await using (var db = h.CreateContext())
        {
            Assert.False(await db.GymPlanVersions.AnyAsync(v => v.PublishedById == w.Moderator.Id));
        }

        Assert.Null(await maps.VersionAsync(w.GymId, 1));
        var revision = (await maps.DraftAsync(w.GymId)).Revision;
        var gone = await Assert.ThrowsAsync<UserFacingException>(() => maps.RestoreAsync(w.GymId, 1, revision));
        Assert.Equal(GymMapService.NoVersionMessage, gone.Message);
        Assert.True((await maps.RestoreAsync(w.GymId, 2, revision)).Stored);
        var draft = await maps.DraftAsync(w.GymId);
        Assert.Equal(("Floor 2", true), (draft.Document.Floors[0].Name, draft.Differs));
        Assert.Equal("Floor 51", (await maps.PublishedAsync(w.GymId))!.Floors[0].Name);
    }

    [Fact]
    public async Task AnArchivedSection_LeavesThePublishedMapTheDraftAndARestore()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var slab = await SectionKit.SectionsAs(h, w.Owner).AddAsync(w.GymId, "Slab");
        var floor = GymMapKit.Floor(GymMapKit.Section(w.SectionId), GymMapKit.Section(slab.Id, x: 6));
        await GymMapKit.PublishAsync(h, w.Owner, w.GymId, new([floor]));
        var maps = GymMapKit.MapsAs(h, w.Owner);
        var saved = await maps.SaveDraftAsync(w.GymId, new([floor with { Sections = [floor.Sections[0], GymMapKit.Section(slab.Id, "Old slab", 6)] }]), 2);

        await SectionKit.SectionsAs(h, w.Owner).SetArchivedAsync(slab.Id, true);

        Assert.Equal([w.SectionId], Ids((await maps.PublishedAsync(w.GymId))!));
        var version = (await maps.VersionAsync(w.GymId, 1))!;
        Assert.Equal([w.SectionId], Ids(version.Document));
        Assert.Equal([w.SectionId, slab.Id], Ids(version.Shown));
        Assert.Equal(["Slab"], version.Gone);
        Assert.Equal(["Cave", "Slab"], version.Shown.Floors[0].Sections.Select(s => s.Name));
        var draft = await maps.DraftAsync(w.GymId);
        Assert.Equal([w.SectionId], Ids(draft.Document));
        Assert.Equal([w.SectionId], draft.Sections.Select(s => s.Id));
        var nothing = await Assert.ThrowsAsync<UserFacingException>(() => maps.PublishAsync(w.GymId, saved.Revision));
        Assert.Equal(GymMapService.NothingChangedMessage, nothing.Message);
        var restored = await maps.RestoreAsync(w.GymId, 1, saved.Revision);
        Assert.DoesNotContain(slab.Id.ToString(), (await GymMapKit.PlanAsync(h, w.GymId)).Draft!, StringComparison.Ordinal);
        Assert.True(restored.Stored);
        Assert.Equal("Slab", (await SectionKit.StoredAsync(h, slab.Id)).Name);
    }

    private static IEnumerable<Guid> Ids(GymMapDocument map) => map.Floors.SelectMany(f => f.Sections).Select(s => s.Id);
}
