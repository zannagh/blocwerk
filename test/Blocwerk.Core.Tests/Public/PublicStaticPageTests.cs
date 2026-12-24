// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Runtime.CompilerServices;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Public;
using Blocwerk.Web.Components.Pages.Public;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// The static pages a visitor of a public wall gets: the wall with its published boulders, and a boulder with its comments
/// and clips as one visit sees them, with nothing of a person who does not share their info but a pseudonym and a
/// skeleton. A wall that is not public, or any wall with the switch off, shows nothing. The pages have no handler and no
/// render mode: they are plain HTML, and nothing on them can write.
/// </summary>
public sealed class PublicStaticPageTests
{
    [Fact]
    public async Task TheWallPage_ShowsThePublicWallAndItsBoulders_AndAsksToSignInForAccess()
    {
        using var w = await VisitorContentWorld.CreateAsync();

        var html = await RenderWallAsync(w, w.Harness.WallId, PublicWallsSwitch.On);

        Assert.Contains("Test Wall", html, StringComparison.Ordinal);
        Assert.Contains($"/public/walls/{w.Harness.WallId}/boulders/{w.BoulderId}", html, StringComparison.Ordinal);
        Assert.Contains("Sign in to request access", html, StringComparison.Ordinal);
        Assert.DoesNotContain(w.Harness.Owner.Id.ToString(), html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AGymsWall_LeadsBackToItsGym_AHomeWallToAllWalls_AndAHiddenGymIsNotNamed()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        Assert.Contains("href=\"/public/walls\"", await RenderWallAsync(w, w.Harness.WallId, PublicWallsSwitch.On), StringComparison.Ordinal);
        var (gymId, _) = await Gyms.GymKit.GymAsync(w.Harness, "Blockhaus");
        await Gyms.GymKit.PutWallIntoAsync(w.Harness, gymId);

        var inGym = await RenderWallAsync(w, w.Harness.WallId, PublicWallsSwitch.On);
        var off = await RenderWallAsync(w, w.Harness.WallId, PublicWallsSwitch.Off);
        await Gyms.GymKit.HideAsync(w.Harness, gymId);
        var hidden = await RenderWallAsync(w, w.Harness.WallId, PublicWallsSwitch.On);

        Assert.Contains($"href=\"/public/gyms/{gymId}\"", inGym, StringComparison.Ordinal);
        Assert.Contains("Blockhaus", inGym, StringComparison.Ordinal);
        Assert.Contains("Test Wall", hidden, StringComparison.Ordinal);
        foreach (var html in new[] { off, hidden })
        {
            Assert.DoesNotContain("Blockhaus", html, StringComparison.Ordinal);
            Assert.Contains("href=\"/public/walls\"", html, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task APrivateWall_AndAnyWallWithTheSwitchOff_ShowNothing()
    {
        using var w = await VisitorContentWorld.CreateAsync();

        var off = await RenderWallAsync(w, w.Harness.WallId, PublicWallsSwitch.Off);
        await w.SetPublicAsync(false);
        var closed = await RenderWallAsync(w, w.Harness.WallId, PublicWallsSwitch.On);
        var boulder = await RenderBoulderAsync(w, PublicWallsSwitch.On);

        foreach (var html in new[] { off, closed })
        {
            Assert.Contains("This wall isn't public", html, StringComparison.Ordinal);
            Assert.DoesNotContain("Test Wall", html, StringComparison.Ordinal);
        }

        Assert.Contains("This boulder isn't public", boulder, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheBoulderPage_ShowsASharingPersonsWords_AndOnlyASkeletonOfEverybodyElse()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await w.CommentAsync(w.Sharing, "Use the left heel");
        await w.CommentAsync(w.Hidden, "My secret beta for this one");
        var shown = await w.VideoAsync(w.Sharing);
        var hidden = await w.VideoAsync(w.Hidden);

        var html = await RenderBoulderAsync(w, PublicWallsSwitch.On);

        Assert.Contains("Use the left heel", html, StringComparison.Ordinal);
        Assert.Contains(w.Sharing.DisplayName, html, StringComparison.Ordinal);
        Assert.Contains("public-comment-skeleton", html, StringComparison.Ordinal);
        Assert.Contains("hidden", html, StringComparison.Ordinal);
        Assert.DoesNotContain("My secret beta", html, StringComparison.Ordinal);
        Assert.DoesNotContain(w.Hidden.DisplayName, html, StringComparison.Ordinal);
        Assert.Contains($"/api/beta-videos/{shown}", html, StringComparison.Ordinal);
        Assert.DoesNotContain(hidden.ToString(), html, StringComparison.OrdinalIgnoreCase);
        foreach (var person in new[] { w.Sharing.Id, w.Hidden.Id, w.Harness.Owner.Id })
        {
            Assert.DoesNotContain(person.ToString(), html, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task ACircuitsPage_ShowsItsRangeBesideTheName()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await using (var db = w.Harness.CreateContext())
        {
            var boulder = await db.Boulders.SingleAsync(b => b.Id == w.BoulderId);
            (boulder.Grade, boulder.LapGrades) = ("5", ["6A", "6B"]);
            await db.SaveChangesAsync();
        }

        Assert.Matches("public-boulder-grade\">5(\u2013|&#x2013;)6B<", await RenderBoulderAsync(w, PublicWallsSwitch.On));
    }

    [Fact]
    public async Task EachLoadOfABoulderPage_IsANewVisit()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var pages = Pages(w, PublicWallsSwitch.On);

        var first = await pages.BoulderAsync(w.Harness.WallId, w.BoulderId, null);
        var second = await pages.BoulderAsync(w.Harness.WallId, w.BoulderId, null);

        Assert.NotNull(first);
        Assert.NotEqual(first.Visit, second!.Visit);
        Assert.NotNull(w.Visits.Open(first.Visit, w.Harness.WallId));
    }

    [Fact]
    public void ThePublicPages_HaveNoRenderModeAndNoHandler()
    {
        var folder = Path.Combine(RepoRoot(), "src", "Blocwerk.Web", "Components", "Pages", "Public");
        var files = Directory.GetFiles(folder, "*.razor*");

        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            // StreamRendering would start the response before a 404 status or no-store could be set.
            foreach (var marker in new[] { "@rendermode", "StreamRendering", "@onclick", "@onchange", "@oninput", "@onsubmit", "@bind", "EventCallback", "<form" })
            {
                Assert.False(text.Contains(marker, StringComparison.Ordinal), $"{Path.GetFileName(file)} has {marker}");
            }
        }
    }

    [Fact]
    public void ThePublicPages_UseAPlainLayout_AndNothingAboveThemStartsACircuit()
    {
        var root = RepoRoot();
        var layout = File.ReadAllText(Path.Combine(root, "src", "Blocwerk.Web", "Components", "Layout", "PublicLayout.razor"));
        var app = File.ReadAllText(Path.Combine(root, "src", "Blocwerk.Web", "Components", "BlocwerkApp.razor"));

        foreach (var page in new[] { typeof(PublicWallsPage), typeof(PublicWallPage), typeof(PublicBoulderPage) })
        {
            var attribute = Assert.Single(page.GetCustomAttributes(typeof(LayoutAttribute), inherit: true).Cast<LayoutAttribute>());
            Assert.Equal(typeof(Blocwerk.Web.Components.Layout.PublicLayout), attribute.LayoutType);
            Assert.True(Blocwerk.Authentication.Kiosk.KioskRestrictions.IsBlockedPageType(page));
            Assert.True(page.IsDefined(typeof(Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute), inherit: true));
        }

        // Inline the one permitted static child before checking for interactive roots.
        var bar = File.ReadAllText(Path.Combine(root, "src", "Blocwerk.Web", "Components", "Layout", "GuestTabBar.razor"));
        var markup = layout.Replace("<GuestTabBar />", bar, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"<[A-Z]", markup);
        Assert.DoesNotContain("rendermode", markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("rendermode", app, StringComparison.OrdinalIgnoreCase);
    }

    private static PublicWallPages Pages(VisitorContentWorld w, PublicWallsSwitch publicWalls) =>
        new(new PublicOnlyDbContextFactory(w.Harness.RootContextFactory, publicWalls), w.Harness.RootContextFactory, w.Visits);

    private static Task<string> RenderWallAsync(VisitorContentWorld w, Guid wallId, PublicWallsSwitch publicWalls) =>
        RenderAsync<PublicWallPage>(w, publicWalls, new() { [nameof(PublicWallPage.WallId)] = wallId });

    private static Task<string> RenderBoulderAsync(VisitorContentWorld w, PublicWallsSwitch publicWalls) =>
        RenderAsync<PublicBoulderPage>(
            w, publicWalls, new() { [nameof(PublicBoulderPage.WallId)] = w.Harness.WallId, [nameof(PublicBoulderPage.BoulderId)] = w.BoulderId });

    private static async Task<string> RenderAsync<TPage>(VisitorContentWorld w, PublicWallsSwitch publicWalls, Dictionary<string, object?> parameters)
        where TPage : IComponent
    {
        var services = new ServiceCollection();
        services.AddSingleton(Pages(w, publicWalls));
        services.AddSingleton(VisitorContentWorld.Nobody());
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<TPage>(ParameterView.FromDictionary(parameters))).ToHtmlString());
    }

    private static string RepoRoot([CallerFilePath] string thisFile = "")
    {
        var dir = new FileInfo(thisFile).Directory;
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Blocwerk.slnx")))
        {
            dir = dir.Parent;
        }

        return dir!.FullName;
    }
}
