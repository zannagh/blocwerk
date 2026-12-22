// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Client.Pages;
using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.OfflineClientViews;
using Blocwerk.Core.Tests.OverlaySnapshots;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Pages.Public;
using Blocwerk.Web.Components.Pages.Walls;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using static Blocwerk.Core.Tests.OfflineClientStore.StoreWorld;

namespace Blocwerk.Core.Tests;

/// <summary>
/// No view of a boulder draws the arrows of its holds: neither the pull direction nor a pinch's squeeze axis. Both belong
/// to the wall editor's Pull tool. Every view here shows a hold that has both, and draws the hold itself.
/// </summary>
public sealed class BoulderViewsHoldArrowsTests
{
    private const string HoldCentre = "cx=\"30.00\" cy=\"40.00\"";

    [Fact]
    public async Task TheWallPhotoOfABoulder_AndOfTheVariantPeek_DrawNoArrows()
    {
        var (panel, hold) = (Panel(), PanelHoldWithArrows());

        var html = await OverlaySnapshotRenderer.RenderAsync<MultiPanelViewer>(new()
        {
            [nameof(MultiPanelViewer.WallId)] = Guid.NewGuid(),
            [nameof(MultiPanelViewer.Panels)] = new List<WallPanelInfo> { panel },
            [nameof(MultiPanelViewer.HoldsByPanel)] = new Dictionary<Guid, IReadOnlyList<PanelHold>> { [panel.Id] = [hold] },
            [nameof(MultiPanelViewer.HighlightedHoldIds)] = new HashSet<Guid> { hold.Id },
        });

        AssertHoldWithoutArrows(html);
    }

    [Fact]
    public async Task TheOldPhotoOfTheComparisonSlider_DrawsNoArrows()
    {
        var (panel, hold) = (Panel(), PanelHoldWithArrows());
        var compare = new PanelCompare(
            [panel],
            new Dictionary<Guid, List<PanelHold>> { [panel.Id] = [hold] },
            new Dictionary<Guid, (HoldType Type, HoldUsage Usage)> { [hold.Id] = (HoldType.Normal, HoldUsage.HandAndFoot) },
            0);

        var html = await OverlaySnapshotRenderer.RenderAsync<PanelCompareLayer>(new()
        {
            [nameof(PanelCompareLayer.Compare)] = compare,
            [nameof(PanelCompareLayer.PanelId)] = panel.Id,
            [nameof(PanelCompareLayer.ImageUrl)] = "/photo",
        });

        AssertHoldWithoutArrows(html);
    }

    /// <summary>The boulder page itself, which members, guests, kiosks and share links all open: on a wall with panels and on one with a single photo.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheBoulderPage_DrawsNoArrows(bool withPanel)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await AddHoldWithArrowsAsync(w, withPanel);

        var (html, _) = await GuestPageRenderTests.RenderAsync<BoulderDetail>(w, VisitorContentWorld.Nobody(), GuestPageRenderTests.Route(w, w.BoulderId));

        Assert.Equal(withPanel, html.Contains("panel-viewer", StringComparison.Ordinal));
        AssertHoldWithoutArrows(html);
    }

    [Fact]
    public async Task TheStaticPublicBoulderPage_DrawsNoArrows()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await AddHoldWithArrowsAsync(w, withPanel: true);
        var publicOnly = new PublicOnlyDbContextFactory(w.Harness.RootContextFactory, PublicWallsSwitch.On);
        await using var provider = new ServiceCollection()
            .AddSingleton(new PublicWallPages(publicOnly, w.Harness.RootContextFactory, w.Visits))
            .AddSingleton(VisitorContentWorld.Nobody())
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, NullLoggerFactory.Instance);

        var html = await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<PublicBoulderPage>(
            ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(PublicBoulderPage.WallId)] = w.Harness.WallId,
                [nameof(PublicBoulderPage.BoulderId)] = w.BoulderId,
            }))).ToHtmlString());

        AssertHoldWithoutArrows(html);
    }

    [Fact]
    public async Task TheOfflineClientsBoulderPage_DrawsNoArrows()
    {
        var wallId = OfflineClientStore.StoreWorld.Wall;
        var source = ViewWorld.CachedDevice(UserA);
        var holds = ViewWorld.HoldsDoc();
        Put(source, UserA, new(source.Docs[(UserA, wallId)].Docs)
        {
            [DataDocumentKinds.Holds] = new(Sha('h'), Json(holds with
            {
                Holds = [.. holds.Holds.Select(h => h with { X = 0.3, Y = 0.4, Pull = new DocumentPoint(0, 0.04), Squeeze = new DocumentPoint(0.04, 0) })],
            })),
        });
        await using var view = await ViewHarness.StartAsync(source, $"walls/{wallId}/boulders/{ViewWorld.Crimp}");

        var html = await view.RenderAsync<BoulderPage>(new() { ["WallId"] = wallId, ["BoulderId"] = ViewWorld.Crimp });

        AssertHoldWithoutArrows(html);
    }

    private static void AssertHoldWithoutArrows(string html)
    {
        Assert.Contains(HoldCentre, html, StringComparison.Ordinal);
        Assert.DoesNotContain("hold-pull", html, StringComparison.Ordinal);
        Assert.DoesNotContain("hold-squeeze", html, StringComparison.Ordinal);
    }

    private static WallPanelInfo Panel() => new(Guid.NewGuid(), 0, 0, true, false, 1, false);

    private static PanelHold PanelHoldWithArrows() =>
        new(Guid.NewGuid(), 0.3, 0.4, 0.02, null, HoldCategory.Hand, PullDx: 0, PullDy: 0.04, SqueezeDx: 0.04, SqueezeDy: 0);

    private static async Task AddHoldWithArrowsAsync(VisitorContentWorld w, bool withPanel)
    {
        await using var db = w.Harness.CreateContext();
        var hold = new Hold { WallId = w.Harness.WallId, X = 0.3, Y = 0.4, Radius = 0.02, PullDx = 0, PullDy = 0.04, SqueezeDx = 0.04, SqueezeDy = 0 };
        if (withPanel)
        {
            var panel = new WallPanel { WallId = w.Harness.WallId, Photo = [1], PhotoContentType = "image/jpeg", PhotoSha256 = new byte[32] };
            db.WallPanels.Add(panel);
            hold.WallPanelId = panel.Id;
        }

        db.Holds.Add(hold);
        db.BoulderHolds.Add(new BoulderHold { BoulderId = w.BoulderId, HoldId = hold.Id });
        await db.SaveChangesAsync();
    }
}
