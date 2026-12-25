// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What the builder's script asks of its page to publish, and the way in from the gym's page.</summary>
public sealed class GymMapPublishingPageTests
{
    [Fact]
    public async Task ASaveSaysWhatChanges_AndPublishingStoresItOrSaysWhyNot()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var page = await BuilderAsync(h, w.Owner, w.GymId);
        var draft = await page.Calls.Latest();
        var saved = await page.Calls.Save(GymMapKit.Map(GymMapKit.Section(w.SectionId)), draft.Revision);
        Assert.NotEmpty(saved.Changes!);

        var stale = await page.Calls.Publish(draft.Revision);
        Assert.False(stale.Stored);
        Assert.Equal(w.Owner.DisplayName, stale.ChangedBy);

        var published = await page.Calls.Publish(saved.Revision);
        Assert.True(published.Stored);
        var after = await page.Calls.Latest();
        Assert.Equal((1, 0), (after.PublishedNumber, after.Changes.Count));
        Assert.Equal(1, Assert.Single(await page.Calls.Versions()).Number);
        Assert.Single((await page.Calls.Version(1))!.Document.Floors[0].Sections);

        var again = await page.Calls.Publish(published.Revision);
        Assert.Equal((false, GymMapService.NothingChangedMessage), (again.Stored, again.Refused));
    }

    [Fact]
    public async Task APictureThatIsTooLargeOrNone_IsRefusedInASentence()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var page = await BuilderAsync(h, w.Owner, w.GymId);
        var large = Substitute.For<IJSStreamReference>();
        large.Length.Returns(GymPlanPictureService.MaxBytes + 1L);
        var none = Substitute.For<IJSStreamReference>();
        none.Length.Returns(4);
        none.OpenReadStreamAsync(Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(new ValueTask<Stream>(new MemoryStream([1, 2, 3, 4])));

        Assert.Equal(GymPlanPictureService.TooLargeMessage, await page.Calls.PutPicture(Guid.NewGuid(), large));
        Assert.Equal(GymPlanPictureImage.UnreadableMessage, await page.Calls.PutPicture(Guid.NewGuid(), none));
    }

    [Fact]
    public async Task TheGymsPeople_HaveTheWayIn_AndNobodyElse()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var stranger = await GymKit.AccountAsync(h, "stranger");
        var drawn = await GymPageAsync(h, w.Owner, w.GymId);
        Assert.Contains("Draw a map of this gym", drawn, StringComparison.Ordinal);
        Assert.Contains("Only the people who run the gym see this button.", drawn, StringComparison.Ordinal);

        await GymMapKit.PublishAsync(h, w.Owner, w.GymId, GymMapKit.Map(GymMapKit.Section(w.SectionId)));

        Assert.Contains("Change the map", await GymPageAsync(h, w.Moderator, w.GymId), StringComparison.Ordinal);
        var other = await GymPageAsync(h, stranger, w.GymId);
        Assert.DoesNotContain("/map\"", other, StringComparison.Ordinal);
    }

    private static async Task<GymMapBuilder> BuilderAsync(WallTestHarness h, User who, Guid gymId) =>
        (await GymPageKit.RenderAsync<GymMapBuilder>(
            h, who, $"gyms/{gymId}/map", new() { ["GymId"] = gymId }, maps: GymMapKit.MapsAs(h, who))).The<GymMapBuilder>();

    private static async Task<string> GymPageAsync(WallTestHarness h, User who, Guid gymId) =>
        (await GymPageKit.RenderAsync<GymPage>(
            h, who, $"gyms/{gymId}", new() { ["GymId"] = gymId }, maps: GymMapKit.MapsAs(h, who))).Html;
}
