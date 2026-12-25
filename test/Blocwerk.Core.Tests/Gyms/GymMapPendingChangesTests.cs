// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Services;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What publishing would change, as the builder asks before anything is published.</summary>
public sealed class GymMapPendingChangesTests
{
    [Fact]
    public async Task TheyAreWhatPublishingStores_AndNoneAfterwards()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var maps = GymMapKit.MapsAs(h, w.Moderator);
        Assert.Empty(await maps.ChangesAsync(w.GymId));
        var saved = await maps.SaveDraftAsync(w.GymId, GymMapKit.Map(GymMapKit.Section(w.SectionId)), 0);

        var pending = await maps.ChangesAsync(w.GymId);

        Assert.NotEmpty(pending);
        await maps.PublishAsync(w.GymId, saved.Revision);
        Assert.Equal(GymMapChanges.Summary(pending), Assert.Single(await maps.VersionsAsync(w.GymId)).Summary);
        Assert.Empty(await maps.ChangesAsync(w.GymId));
    }

    [Fact]
    public async Task ARemoval_SaysWhereItsBouldersGo()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await GymMapKit.PublishAsync(h, w.Owner, w.GymId, GymMapKit.Map(GymMapKit.Section(w.SectionId)));
        var maps = GymMapKit.MapsAs(h, w.Owner);
        var draft = await maps.DraftAsync(w.GymId);
        var removed = new GymMapDocument([draft.Document.Floors[0] with { Sections = [] }], [new(w.SectionId, null)]);

        await maps.SaveDraftAsync(w.GymId, removed, draft.Revision);

        var change = Assert.Single(await maps.ChangesAsync(w.GymId));
        Assert.Equal((GymMapChangeKind.Removed, "Cave", "1 boulder goes to the archive"), (change.Kind, change.What, change.More));
    }

    [Fact]
    public async Task OnlyTheGymsPeople_MayAsk_AndNobodyOnAKiosk()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var stranger = await GymKit.AccountAsync(h, "stranger");
        var tablet = Substitute.For<IKioskContext>();
        tablet.IsKiosk.Returns(true);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymMapKit.MapsAs(h, stranger).ChangesAsync(w.GymId));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => GymMapKit.MapsAs(h, w.Owner, tablet).ChangesAsync(w.GymId));
    }
}
