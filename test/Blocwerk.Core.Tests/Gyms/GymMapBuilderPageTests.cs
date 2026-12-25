// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Web.Components.Pages.Gyms;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The builder's page: who gets it, and what its script hears of a save.</summary>
public sealed class GymMapBuilderPageTests
{
    private const string Builder = "class=\"gym-build\"";

    [Fact]
    public async Task OnlyTheGymsPeople_GetTheBuilder_AnybodyElseHearsOfNoGym()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        foreach (var who in new[] { w.Owner, w.Moderator })
        {
            var html = (await RenderAsync(h, who, w.GymId)).Html;
            Assert.Contains(Builder, html, StringComparison.Ordinal);
            Assert.DoesNotContain("Gym not found.", html, StringComparison.Ordinal);
        }

        var stranger = await GymKit.AccountAsync(h, "stranger");
        (User? Who, Guid Gym, IKioskContext? Kiosk)[] others = [(stranger, w.GymId, null), (null, w.GymId, null), (w.Owner, Guid.NewGuid(), null), (w.Owner, w.GymId, kiosk)];
        foreach (var (who, gym, tablet) in others)
        {
            var html = (await RenderAsync(h, who, gym, tablet)).Html;
            Assert.Contains("Gym not found.", html, StringComparison.Ordinal);
            Assert.DoesNotContain(Builder, html, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ASave_StoresWithItsRevision_AndSaysWhoWasFirst()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var page = (await RenderAsync(h, w.Owner, w.GymId)).The<GymMapBuilder>();
        var draft = await page.Calls.Latest();
        var mine = Labelled(draft.Document, "Bar");

        var saved = await page.Calls.Save(mine, draft.Revision);
        Assert.True(saved.Stored);
        Assert.Equal("Bar", Assert.Single((await page.Calls.Latest()).Document.Floors[0].Labels).Text);

        var other = await page.Calls.Save(Labelled(draft.Document, "Desk"), draft.Revision);
        Assert.False(other.Stored);
        Assert.Equal(saved.Revision, other.Revision);
        Assert.Equal(w.Owner.DisplayName, other.ChangedBy);
        Assert.NotNull(other.ChangedAt);

        // The same again, as after an answer that got lost.
        var again = await page.Calls.Save(mine, draft.Revision);
        Assert.True(again.Stored);
        Assert.Equal(saved.Revision, again.Revision);
    }

    [Fact]
    public async Task ARefusal_ComesAsItsSentence()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var page = (await RenderAsync(h, w.Owner, w.GymId)).The<GymMapBuilder>();
        var draft = await page.Calls.Latest();
        var floor = draft.Document.Floors[0];

        var twice = await page.Calls.Save(new([floor, floor with { Id = Guid.NewGuid() }]), draft.Revision);

        Assert.False(twice.Stored);
        Assert.Equal(GymMapRules.SameFloorNameMessage, twice.Refused);
    }

    private static GymMapDocument Labelled(GymMapDocument map, string text) =>
        new([map.Floors[0] with { Labels = [new GymMapLabel(Guid.NewGuid(), text, 2, 2)] }]);

    private static Task<GymPageKit> RenderAsync(WallTestHarness h, User? who, Guid gymId, IKioskContext? kiosk = null) =>
        GymPageKit.RenderAsync<GymMapBuilder>(
            h, who, $"gyms/{gymId}/map", new() { ["GymId"] = gymId }, maps: GymMapKit.MapsAs(h, who, kiosk), kiosk: kiosk);
}
