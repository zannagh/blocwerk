// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Blocwerk.Core.Access;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Tests.Gyms;
using Blocwerk.Web.Components.Pages.Public;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>The pages of a gym, a section and a boulder for somebody who is not signed in, with the server's drawing of the map.</summary>
public sealed class PublicGymPageTests
{
    private const string Hostile = " <script>\"'</text></title>&";

    [Fact]
    public async Task TheThreePages_LeadFromOneToTheNext_AndShowNothingOfAnybody()
    {
        using var h = new WallTestHarness();
        var w = await PublicGymWorld.CreateAsync(h);

        var gym = await GymPageAsync(h, w.GymId);
        var section = await SectionPageAsync(h, w.GymId, w.SectionId);
        var boulder = await BoulderPageAsync(h, w.GymId, w.Red);

        Assert.Contains($"href=\"/public/gyms/{w.GymId}/sections/{w.SectionId}\"", gym, StringComparison.Ordinal);
        Assert.Contains("<svg", gym, StringComparison.Ordinal);
        Assert.Contains($"href=\"/public/gyms/{w.GymId}/boulders/{w.Red}\"", section, StringComparison.Ordinal);
        Assert.Contains($"returnUrl={Uri.EscapeDataString($"/gyms/{w.GymId}/sections/{w.SectionId}")}", section, StringComparison.Ordinal);
        Assert.Contains("No arete", boulder, StringComparison.Ordinal);
        Assert.Contains($"returnUrl={Uri.EscapeDataString($"/gyms/{w.GymId}/boulders/{w.Red}")}", boulder, StringComparison.Ordinal);
        foreach (var page in new[] { gym, section, boulder })
        {
            w.AssertNothingUnseen(page);
            Assert.DoesNotContain("<form", page, StringComparison.Ordinal);
            Assert.Contains("noindex", page, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task TheGymPage_HasThreePages_WithLinksThatWorkWithoutAScript()
    {
        using var h = new WallTestHarness();
        var w = await PublicGymWorld.CreateAsync(h);

        var gym = await GymPageAsync(h, w.GymId);

        // The last two stand beside the map in a wide window, in place of the first three.
        Assert.Equal(["Info", "Map", "Sections", "Sections", "Info"], Regex.Matches(gym, $"<a href=\"/public/gyms/{w.GymId}#gym-page-\\d\"[^>]*>([A-Z][a-z]+)</a>").Select(m => m.Groups[1].Value));
        Assert.Equal(3, Regex.Matches(gym, "id=\"gym-page-\\d\"").Count);
        Assert.Contains("data-initial-page=\"1\"", gym, StringComparison.Ordinal);
        Assert.Contains("rel=\"noopener noreferrer\"", gym, StringComparison.Ordinal);
        Assert.Contains("href=\"/privacy\"", gym, StringComparison.Ordinal);
        Assert.DoesNotContain("Log by grade", gym, StringComparison.Ordinal);
        Assert.DoesNotContain("Run this gym", gym, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AMapWithNothingDrawn_IsNone_AndTheSectionsOpenFirst()
    {
        using var h = new WallTestHarness();
        var w = await PublicGymWorld.CreateAsync(h);
        await using (var db = h.CreateContext())
        {
            var map = db.GymPlanVersions.Single(v => v.GymId == w.GymId);
            map.Content = JsonSerializer.Serialize(new GymMapDocument([new GymMapFloor(Guid.NewGuid(), "Ground", 60, 40, null, [], [], [])]), JsonSerializerOptions.Web);
            await db.SaveChangesAsync();
        }

        var gym = await GymPageAsync(h, w.GymId);

        Assert.Equal(["Info", "Sections"], Regex.Matches(gym, $"<a href=\"/public/gyms/{w.GymId}#gym-page-\\d\"[^>]*>([A-Z][a-z]+)</a>").Select(m => m.Groups[1].Value));
        Assert.Contains("data-initial-page=\"1\"", gym, StringComparison.Ordinal);
        Assert.DoesNotContain("gym-map-page", gym, StringComparison.Ordinal);
        Assert.Contains($"/public/gyms/{w.GymId}/sections/{w.SectionId}", gym, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheGymPage_DrawsEveryBouldersDot_AsALinkOnlyAScriptMakesTappable()
    {
        using var h = new WallTestHarness();
        var w = await PublicGymWorld.CreateAsync(h);

        var gym = await GymPageAsync(h, w.GymId);

        Assert.Contains($"class=\"gym-plan-dotlink\" href=\"/public/gyms/{w.GymId}/boulders/{w.Red}\" tabindex=\"-1\" aria-hidden=\"true\"", gym, StringComparison.Ordinal);
        Assert.Contains("data-fluid=\"", gym, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABoulderPage_ShowsTheGymsStylesAsChips_AndNoVotedOne()
    {
        using var h = new WallTestHarness();
        var w = await PublicGymWorld.CreateAsync(h);
        var bare = await BoulderPageAsync(h, w.GymId, w.Red);
        await w.NameAndVoteAsync(h);

        var page = await BoulderPageAsync(h, w.GymId, w.Red);

        Assert.DoesNotContain("public-chips", bare, StringComparison.Ordinal);
        Assert.Matches("<li[^>]*>Dynamic</li>\\s*<li[^>]*>Heel hook</li>", page);
        Assert.DoesNotContain(">Power<", page, StringComparison.Ordinal);
        Assert.DoesNotContain(">Crimp<", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APlaceOutsideItsSection_HasNoDot_AndTheBoulderIsStillListed()
    {
        using var h = new WallTestHarness();
        var w = await PublicGymWorld.CreateAsync(h);

        var section = await SectionPageAsync(h, w.GymId, w.SectionId);

        Assert.Contains("Far one", section, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(section, "<circle"));
        Assert.DoesNotContain("cx=\"19\"", section, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheSectionPage_CropsTheMapToTheSection_ItsDotsLeadingToTheirBoulders()
    {
        using var h = new WallTestHarness();
        var w = await PublicGymWorld.CreateAsync(h, Hostile);

        var section = await SectionPageAsync(h, w.GymId, w.SectionId);
        var svg = XElement.Parse(Regex.Match(section, "<svg.*?</svg>", RegexOptions.Singleline).Value);

        // The square from 1,1 to 17,17 with 1.6 around it.
        Assert.Equal("-0.6 -0.6 19.2 19.2", svg.Attribute("viewBox")!.Value);
        var dot = Assert.Single(svg.Descendants("a"), a => a.Attribute("href")!.Value == $"/public/gyms/{w.GymId}/boulders/{w.Red}");
        Assert.Equal("Red one" + Hostile + ", 6A", dot.Attribute("aria-label")!.Value);
        Assert.Equal("6A", Assert.Single(dot.Descendants("text")).Value);
        Assert.DoesNotContain("gym-plan-floors", section, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASectionPageWithoutADot_StillShowsWhereTheSectionIs()
    {
        using var h = new WallTestHarness();
        var w = await PublicGymWorld.CreateAsync(h);
        await using (var db = h.CreateContext())
        {
            db.Boulders.Single(b => b.Id == w.Red).PlanX = null;
            await db.SaveChangesAsync();
        }

        var section = await SectionPageAsync(h, w.GymId, w.SectionId);

        Assert.Contains("aria-label=\"Map of Cave and what is around it.\"", section, StringComparison.Ordinal);
        Assert.DoesNotContain("<circle", section, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABoulderOfSeveralColours_HasADotInFourQuarters()
    {
        using var h = new WallTestHarness();
        var w = await PublicGymWorld.CreateAsync(h);
        await using (var db = h.CreateContext())
        {
            db.Boulders.Single(b => b.Id == w.Red).HoldColor = SectionColors.Several;
            await db.SaveChangesAsync();
        }

        var svg = Regex.Match(await BoulderPageAsync(h, w.GymId, w.Red), "<svg(?=[^>]*data-view).*?</svg>", RegexOptions.Singleline).Value;

        Assert.Equal(4, Regex.Matches(svg, "<path d=\"M3 4L[^\"]*Z\" fill=\"#[0-9a-f]{6}\"").Count);
        Assert.Contains("fill=\"none\"", Assert.Single(Regex.Matches(svg, "<circle[^>]*>")).Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HiddenClosedGoneAnotherGyms_AndTheSwitchOff_ShowNothing()
    {
        using var h = new WallTestHarness();
        var w = await PublicGymWorld.CreateAsync(h);
        var off = PublicWallsSwitch.Off;

        string[] pages =
        [
            await GymPageAsync(h, w.Hidden.Gym), await SectionPageAsync(h, w.Hidden.Gym, w.Hidden.Section),
            await BoulderPageAsync(h, w.Hidden.Gym, w.Hidden.Boulder), await SectionPageAsync(h, w.GymId, w.ShutSectionId),
            await SectionPageAsync(h, w.GymId, w.Other.Section), await BoulderPageAsync(h, w.GymId, w.Gone.Draft),
            await BoulderPageAsync(h, w.GymId, w.Gone.Archived), await BoulderPageAsync(h, w.GymId, w.Gone.Taken),
            await BoulderPageAsync(h, w.GymId, w.Gone.Reported), await BoulderPageAsync(h, w.GymId, w.Gone.Shut), await BoulderPageAsync(h, w.GymId, w.Other.Boulder),
            await SectionPageAsync(h, w.GymId, w.SectionId, off), await BoulderPageAsync(h, w.GymId, w.Red, off),
        ];

        var listed = await GymPageAsync(h, w.GymId, off);
        Assert.Contains("Public gyms aren", listed, StringComparison.Ordinal);
        Assert.DoesNotContain("Blockhaus", listed, StringComparison.Ordinal);

        // A hidden gym reads exactly like one that never was, apart from the address asked for.
        var nobody = Guid.NewGuid();
        Assert.Equal(
            (await GymPageAsync(h, nobody)).Replace(nobody.ToString(), "id", StringComparison.Ordinal),
            pages[0].Replace(w.Hidden.Gym.ToString(), "id", StringComparison.Ordinal));
        Assert.All(pages, page =>
        {
            Assert.Contains("not found", page, StringComparison.Ordinal);
            Assert.Contains("If it is a gym you belong to,", page, StringComparison.Ordinal);
            Assert.Contains("href=\"/account/login?returnUrl=%2Fgyms%2F", page, StringComparison.Ordinal);
            Assert.DoesNotContain("<svg", page, StringComparison.Ordinal);
            Assert.DoesNotContain("Red one", page, StringComparison.Ordinal);
            Assert.DoesNotContain("Cave", page, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task HostileText_StaysText_OnPagesInTitlesAttributesAndTheDrawing()
    {
        using var h = new WallTestHarness();
        var w = await PublicGymWorld.CreateAsync(h, Hostile);

        string[] pages = [await GymPageAsync(h, w.GymId), await SectionPageAsync(h, w.GymId, w.SectionId), await BoulderPageAsync(h, w.GymId, w.Red)];

        Assert.All(pages, page =>
        {
            Assert.DoesNotContain("<script", page, StringComparison.Ordinal);
            Assert.Single(Regex.Matches(page, "</title>"));
            Assert.Equal(Regex.Matches(page, "<text[ >]").Count, Regex.Matches(page, "</text>").Count);

            // The drawing still parses, and the words come out as they went in.
            var svg = XElement.Parse(Regex.Match(page, "<svg(?=[^>]*aria-label=\"Map of).*?</svg>", RegexOptions.Singleline).Value);
            // What only shows zoomed out to the whole floor is another matter.
            var words = svg.Descendants("text").Where(t => t.Attribute("class")?.Value.Contains("gym-plan-beyond") != true).Select(t => string.Join(' ', t.Elements("tspan").Select(s => s.Value))).ToList();
            // The section's piece of the map leaves out a label too long for it.
            Assert.Equal(page != pages[1], words.Contains("Entrance" + Hostile));
            Assert.Contains(svg.Descendants("a"), a => a.Attribute("aria-label")!.Value == "Cave" + Hostile);
            Assert.Contains(svg.Attribute("aria-label")!.Value, new[]
            {
                "Map of Ground" + Hostile, $"Map of Cave{Hostile} with its boulders. The list below has them all.",
            });
        });
    }

    [Fact]
    public async Task SomebodySignedIn_IsSentToTheirOwnPage()
    {
        using var h = new WallTestHarness();
        var w = await PublicGymWorld.CreateAsync(h);
        var (section, boulder) = (SignedIn(), SignedIn());

        await GymPageKit.RenderAsync<PublicSectionPage>(h, null, "public", Section(w.GymId, w.SectionId), http: section);
        await GymPageKit.RenderAsync<PublicGymBoulderPage>(h, null, "public", Boulder(w.GymId, w.Red), http: boulder);

        Assert.Equal($"/gyms/{w.GymId}/sections/{w.SectionId}", section.Response.Headers.Location.ToString());
        Assert.Equal($"/gyms/{w.GymId}/boulders/{w.Red}", boulder.Response.Headers.Location.ToString());
    }

    private static DefaultHttpContext SignedIn() =>
        new() { User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity("test")) };

    private static Dictionary<string, object?> Section(Guid gym, Guid section) =>
        new() { [nameof(PublicSectionPage.GymId)] = gym, [nameof(PublicSectionPage.SectionId)] = section };

    private static Dictionary<string, object?> Boulder(Guid gym, Guid boulder) =>
        new() { [nameof(PublicGymBoulderPage.GymId)] = gym, [nameof(PublicGymBoulderPage.BoulderId)] = boulder };

    private static Task<string> GymPageAsync(WallTestHarness h, Guid gym, PublicWallsSwitch? walls = null) =>
        RenderAsync<PublicGymsPage>(h, new() { [nameof(PublicGymsPage.GymId)] = gym }, walls);

    private static Task<string> SectionPageAsync(WallTestHarness h, Guid gym, Guid section, PublicWallsSwitch? walls = null) =>
        RenderAsync<PublicSectionPage>(h, Section(gym, section), walls);

    private static Task<string> BoulderPageAsync(WallTestHarness h, Guid gym, Guid boulder, PublicWallsSwitch? walls = null) =>
        RenderAsync<PublicGymBoulderPage>(h, Boulder(gym, boulder), walls);

    private static async Task<string> RenderAsync<TPage>(WallTestHarness h, Dictionary<string, object?> route, PublicWallsSwitch? walls)
        where TPage : IComponent
    {
        var parameters = new Dictionary<string, object?> { [nameof(WithHead<TPage>.Page)] = route.ToDictionary(p => p.Key, p => p.Value!) };
        return (await GymPageKit.RenderAsync<WithHead<TPage>>(h, null, "public/gyms", parameters, walls, js: Substitute.For<IJSRuntime>())).Html;
    }
}
