// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Web.Components.Pages.Gyms;
using Blocwerk.Web.Components.Pages.Sessions;
using Blocwerk.Web.Components.Pages.Walls;
using Blocwerk.Web.Components.Shared;
using Microsoft.EntityFrameworkCore;
using GymPage = Blocwerk.Web.Components.Pages.Gyms.GymPage;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The gym pages in the browser: the two lists and their switch, adding a gym after the duplicate check, and one gym with its grade buttons.</summary>
public sealed class GymPagesTests
{
    [Fact]
    public async Task TheBrowser_ListsGymsNotTheHiddenOnes_AndSwitchesToTheHomeWalls()
    {
        using var h = new WallTestHarness();
        var reader = await GymKit.AccountAsync(h, "reader");
        var ((open, _), (hidden, _)) = (await GymKit.GymAsync(h, "Blockhaus"), await GymKit.GymAsync(h, "Kellerwand"));
        await GymKit.HideAsync(h, hidden);

        var first = await GymPageKit.RenderAsync<GymList>(h, reader, "gyms");

        Assert.Contains($"href=\"/gyms/{open}\"", first.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Kellerwand", first.Html + first.State(), StringComparison.Ordinal);
        Assert.Contains("href=\"/walls\"", first.Html, StringComparison.Ordinal);
        Assert.Matches("aria-current=\"page\"[^>]*>Gyms</a>", first.Html);
        Assert.EndsWith("/gyms", first.Navigation.Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheReadersOwnGyms_AreListedOnce_AboveTheOthers()
    {
        using var h = new WallTestHarness();
        var ((mine, owner), (other, _)) = (await GymKit.GymAsync(h, "Blockhaus"), await GymKit.GymAsync(h, "Kegelhof"));

        var html = (await GymPageKit.RenderAsync<GymList>(h, owner, "gyms")).Html;

        Assert.Equal(2, html.Split($"href=\"/gyms/{mine}\"").Length);
        Assert.InRange(html.IndexOf("Other gyms", StringComparison.Ordinal), html.IndexOf(mine.ToString(), StringComparison.Ordinal), html.IndexOf(other.ToString(), StringComparison.Ordinal));

        // Nobody else's: one list without headings.
        var plain = (await GymPageKit.RenderAsync<GymList>(h, await GymKit.AccountAsync(h, "reader"), "gyms")).Html;
        Assert.DoesNotContain("Other gyms", plain, StringComparison.Ordinal);
        Assert.Contains(mine.ToString(), plain, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnlyAnAppAdmin_IsOfferedToAddAGym_AndReachesThePage()
    {
        using var h = new WallTestHarness();
        var (_, gymAdmin) = await GymKit.GymAsync(h);
        const string link = "href=\"/gyms/create\"";

        Assert.DoesNotContain(link, (await GymPageKit.RenderAsync<GymList>(h, gymAdmin, "gyms")).Html, StringComparison.Ordinal);
        Assert.Contains(link, (await GymPageKit.RenderAsync<GymList>(h, await GymKit.AccountAsync(h, "admin", appAdmin: true), "gyms")).Html, StringComparison.Ordinal);
        var rule = typeof(GymCreate).GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), false);
        Assert.Equal(Blocwerk.Authentication.Authorization.BlocwerkPolicies.AppAdmin, Assert.IsType<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>(Assert.Single(rule)).Policy);
    }

    [Fact]
    public async Task HomeWalls_KeepTheirRoute_BrowseLeadsToThem_AndAGymListsItsWalls()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var page = typeof(WallList).GetCustomAttributes(typeof(Microsoft.AspNetCore.Components.RouteAttribute), false);
        Assert.Equal("/walls", Assert.IsType<Microsoft.AspNetCore.Components.RouteAttribute>(Assert.Single(page)).Template);
        Assert.Equal(("/walls", "/gyms"), (WallBrowse.HomeWallsHref, WallBrowse.GymsHref));

        // The menu's first entry reads "Browse" and leads to /walls, where the switch leads on to the gyms; it is marked on both.
        var menu = File.ReadAllText(Path.Combine(FeedBulkSiteScanner.RepoRoot(), "src/Blocwerk.Web/Components/Layout/MainLayout.razor"));
        var entry = menu.IndexOf("<a href=\"/walls\" class=\"nav-item\" data-nav-also=\"/gyms\">", StringComparison.Ordinal);
        Assert.True(entry >= 0, "The menu has no entry for /walls.");
        Assert.Contains("<span>Browse</span>", menu[entry..menu.IndexOf("</a>", entry, StringComparison.Ordinal)], StringComparison.Ordinal);

        // The owner's own wall is a home wall until it is put into a gym; then the gym page lists it.
        var (gymId, _) = await GymKit.GymAsync(h);
        Assert.Empty(await GymKit.ServiceAs(h, h.Owner).WallsAsync(gymId));
        await GymKit.PutWallIntoAsync(h, gymId);
        var gym = await GymPageKit.RenderAsync<GymPage>(h, h.Owner, $"gyms/{gymId}", new() { [nameof(GymPage.GymId)] = gymId });
        Assert.Contains($"href=\"/walls/{h.WallId}\"", gym.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddingAGym_ShowsSimilarOnesInTheTownFirst_ThenAddsIt_AndSaysEachRefusalAsTheServiceDoes()
    {
        using var h = new WallTestHarness();
        var (sam, stranger) = (await GymKit.AccountAsync(h, "sam", appAdmin: true), await GymKit.AccountAsync(h, "stranger", appAdmin: true));
        var ((similar, _), (elsewhere, _), (hidden, _)) = (await GymKit.GymAsync(h, "Blockhaus"), await GymKit.GymAsync(h, "Blockhaus Nord"), await GymKit.GymAsync(h, "Blockhaus Keller"));
        await GymKit.HideAsync(h, hidden);
        await using (var db = h.CreateContext())
        {
            await db.Gyms.Where(g => g.Id == elsewhere).ExecuteUpdateAsync(s => s.SetProperty(g => g.Address, "Hafenstr. 2, Kiel"));
        }

        var kit = await GymPageKit.RenderAsync<GymCreate>(h, sam, "gyms/create");
        var page = kit.The<GymCreate>();
        (page.Name, page.Street, page.Town) = ("Blockhaus", "Neue Str. 5", "Freiburg");
        await page.CheckAsync();
        Assert.Equal([similar], page.Similar!.Select(g => g.Id));

        await page.CreateAsync();
        await using var read = h.CreateContext();
        var added = await read.Gyms.SingleAsync(g => g.OwnerId == sam.Id);
        Assert.Equal(("Blockhaus", "Neue Str. 5, Freiburg"), (added.Name, added.Address));
        Assert.EndsWith($"/gyms/{added.Id}", kit.Navigation.Uri, StringComparison.Ordinal);

        for (var i = 1; i < GymService.DailyLimit; i++)
        {
            page.Name = "Halle " + i;
            await page.CreateAsync();
        }

        await page.CreateAsync();
        Assert.Equal(GymService.LimitMessage, page.Error);
        page.Street = string.Empty;
        Assert.False(page.Complete);

        stranger.TermsAcceptedAt = null;
        var refused = (await GymPageKit.RenderAsync<GymCreate>(h, stranger, "gyms/create")).The<GymCreate>();
        (refused.Name, refused.Street, refused.Town) = ("Fels", "Weg 1", "Kiel");
        await refused.CreateAsync();
        Assert.Equal(new TermsNotAcceptedException().Message, refused.Error);
        Assert.False(await read.Gyms.AnyAsync(g => g.OwnerId == stranger.Id));
    }

    [Fact]
    public async Task AGymPage_LogsAClimbByItsGradeButton_AndSaysWhenTheClimbMayCountTwice()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        sam.PreferFontGrades = false;
        var (gymId, _) = await GymKit.GymAsync(h);

        var kit = await GymPageKit.RenderAsync<GymPage>(h, sam, $"gyms/{gymId}", new() { [nameof(GymPage.GymId)] = gymId });
        Assert.Contains("Blockhaus", kit.Html, StringComparison.Ordinal);
        Assert.Contains("Musterstr. 1, Freiburg", kit.Html, StringComparison.Ordinal);
        Assert.Contains(">V5</button>", kit.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("count twice", kit.Html, StringComparison.Ordinal);

        Assert.Contains("Nothing logged yet.", kit.Html, StringComparison.Ordinal);
        var logger = (await GymPageKit.RenderAsync<GradeLogger>(h, sam, $"gyms/{gymId}", new() { [nameof(GradeLogger.GymId)] = gymId })).The<GradeLogger>();
        await logger.LogAsync(new GradeTick("V5", AttemptType.Send));
        await using var db = h.CreateContext();
        var climb = await db.GymAscents.SingleAsync();
        Assert.Equal((sam.Id, (Guid?)gymId, "6C", AttemptType.Send), (climb.UserId, climb.GymId, climb.Grade, climb.Type));
        Assert.Equal(climb.Id, Assert.Single((await GymKit.AscentsAs(h, sam).ListMineAsync(gymId, 0, 20)).Ascents).Id);

        var again = await GymPageKit.RenderAsync<GymPage>(h, sam, $"gyms/{gymId}", new() { [nameof(GymPage.GymId)] = gymId });
        Assert.Contains("Delete the V5 climb", again.Html, StringComparison.Ordinal);
        await again.The<GymClimbs>().DeleteAsync(climb.Id);
        Assert.False(await db.GymAscents.AnyAsync());

        await using (var write = h.CreateContext())
        {
            var external = new ExternalGym { ExternalId = "tl-1", Name = "Blockhaus" };
            write.ExternalGyms.Add(external);
            write.ExternalAscents.Add(new ExternalAscent { UserId = sam.Id, ExternalId = "t-1", ClimbName = "x", ExternalGymId = external.Id, LoggedAt = DateTimeOffset.UtcNow });
            (await write.Gyms.SingleAsync(g => g.Id == gymId)).ExternalGymId = external.Id;
            await write.SaveChangesAsync();
        }

        var linked = await GymPageKit.RenderAsync<GymPage>(h, sam, $"gyms/{gymId}", new() { [nameof(GymPage.GymId)] = gymId });
        Assert.Contains("may count twice", linked.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AHiddenOrMissingGym_IsAMissingPageToAStranger_AndTakesNoClimbFromItsMaintainer()
    {
        using var h = new WallTestHarness();
        var stranger = await GymKit.AccountAsync(h, "stranger");
        var (gymId, owner) = await GymKit.GymAsync(h, "Kellerwand");
        await GymKit.HideAsync(h, gymId);

        foreach (var id in new[] { gymId, Guid.NewGuid() })
        {
            var page = await GymPageKit.RenderAsync<GymPage>(h, stranger, $"gyms/{id}", new() { [nameof(GymPage.GymId)] = id });
            Assert.Contains("Gym not found.", page.Html, StringComparison.Ordinal);
            Assert.DoesNotContain("Kellerwand", page.Html + page.State(), StringComparison.Ordinal);
            Assert.DoesNotContain("grade-pad", page.Html, StringComparison.Ordinal);
        }

        var own = await GymPageKit.RenderAsync<GymPage>(h, owner, $"gyms/{gymId}", new() { [nameof(GymPage.GymId)] = gymId });
        Assert.Contains("Kellerwand", own.Html, StringComparison.Ordinal);
        Assert.Contains("This gym is hidden", own.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("grade-pad", own.Html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AGymPage_HoldsNobodyElse_InMarkupOrState_WhetherTheyShareOrNot(bool shares)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (reader, admin) = (await GymKit.AccountAsync(h, "reader"), await GymKit.AccountAsync(h, "Uwe Unshared", appAdmin: true));
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus", (admin, GymRole.Admin));
        await GymKit.PutWallIntoAsync(h, gymId);
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == owner.Id || u.Id == admin.Id || u.Id == h.Owner.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.SharesInfoOnPublicWalls, shares));
            await db.Users.Where(u => u.Id == h.Owner.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.DisplayName, "Wanda Wallowner"));
        }

        h.Owner.DisplayName = "Wanda Wallowner";

        // A visitor of the gym, a maintainer and an app admin: the page names its reader's own role and nobody.
        foreach (var who in new[] { reader, owner, admin })
        {
            var parameters = new Dictionary<string, object?> { [nameof(GymPage.GymId)] = gymId };
            var pages = new[]
            {
                await GymPageKit.RenderAsync<GymPage>(h, who, $"gyms/{gymId}", parameters),
                await GymPageKit.RenderAsync<GymList>(h, who, "gyms"),
            };
            foreach (var page in pages)
            {
                var held = page.Html + page.State();
                foreach (var other in new[] { owner, admin, h.Owner }.Where(o => o.Id != who.Id))
                {
                    Assert.DoesNotContain(other.DisplayName, held, StringComparison.OrdinalIgnoreCase);
                    Assert.DoesNotContain(other.Id.ToString(), held, StringComparison.OrdinalIgnoreCase);
                    Assert.DoesNotContain(other.Identifier, held, StringComparison.OrdinalIgnoreCase);
                }
            }
        }
    }
}
