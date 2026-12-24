// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Public;
using Blocwerk.Web.Components.Pages.Walls;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// The interactive wall and boulder pages as a public guest gets them, rendered over the real guest reader. Every member
/// service is a recording stand-in: a guest page that calls one fails here.
/// </summary>
public sealed class GuestPageRenderTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AGuestsPages_ShowThePublicWall_OfferTheRightWayIn_AndCallNoMemberService(bool signedIn)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var h = w.Harness;
        var unnamed = await w.BoulderAsync(b => b.CreatedByUserId = w.Hidden.Id);
        await using (var db = h.CreateContext())
        {
            await db.Boulders.Where(b => b.Id == w.BoulderId).ExecuteUpdateAsync(s => s.SetProperty(b => b.CreatedByUserId, w.Sharing.Id));
        }

        var user = VisitorContentWorld.Nobody();
        if (signedIn)
        {
            h.ActingUser = await w.VisitorBlockingAsync(w.Hidden);
            user = h.CurrentUser;
        }

        var wall = await RenderAsync<WallDetail>(w, user, Route(w));
        var named = await RenderAsync<BoulderDetail>(w, user, Route(w, w.BoulderId));
        var other = await RenderAsync<BoulderDetail>(w, user, Route(w, unnamed));

        Assert.Contains("All boulders", wall.Html, StringComparison.Ordinal);
        Assert.Contains($"by {w.Sharing.DisplayName}", named.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("by a setter", other.Html, StringComparison.Ordinal);
        Assert.Contains(GuestNamePool.Last, n => other.Html.Contains(n, StringComparison.Ordinal));

        // The wall page's way in is its banner (GuestWallDemoTests); the "Viewing as guest" notice stays on the boulder page.
        Assert.DoesNotContain("Viewing as guest", wall.Html, StringComparison.Ordinal);
        foreach (var page in new[] { wall, named, other })
        {
            if (page != wall)
            {
                // The boulder page's way in sits under its greyed-out ascent buttons (GuestBoulderDemoTests).
                Assert.DoesNotContain("to log attempts and comment", page.Html, StringComparison.Ordinal);
                Assert.Contains(signedIn ? $"href=\"/walls/{h.WallId}/request-access\"" : "href=\"/account/login?returnUrl=", page.Html, StringComparison.Ordinal);
                Assert.Contains(signedIn ? "Request access</a>" : "Sign in</a>", page.Html, StringComparison.Ordinal);
            }

            Assert.DoesNotContain(signedIn ? "Sign in</a>" : "Request access", page.Html, StringComparison.Ordinal);
            foreach (var secret in new[] { w.Hidden.DisplayName, w.Hidden.Id.ToString(), w.Sharing.Id.ToString(), h.Owner.Id.ToString() })
            {
                Assert.DoesNotContain(secret, page.Html, StringComparison.OrdinalIgnoreCase);
            }

            // Comments, clips, activity, members and stats all read through a member service; none may be asked.
            Assert.All(page.Called, c => Assert.True(c.StartsWith("IKioskContext.", StringComparison.Ordinal) || c.StartsWith("IJSRuntime.", StringComparison.Ordinal), c));
        }
    }

    [Fact]
    public async Task AGuestsPages_AreTheSame_WithAndWithoutGradeVotes()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var nobody = VisitorContentWorld.Nobody();
        await using var db = w.Harness.CreateContext();
        var boulder = await db.Boulders.SingleAsync(b => b.Id == w.BoulderId);
        (boulder.Grade, boulder.CreatedByUserId) = ("6A", w.Sharing.Id); // A named setter: the stand-in names change per drawing.
        await db.SaveChangesAsync();
        var before = (await PagesAsync(w, nobody), await PagesAsync(w, nobody));
        Assert.Equal(before.Item1, before.Item2);

        db.GradeVotes.Add(new GradeVote { BoulderId = w.BoulderId, UserId = w.Sharing.Id, Grade = "7A", Against = "6A", FromProposal = true });
        await db.SaveChangesAsync();

        Assert.Equal(before.Item1, await PagesAsync(w, nobody));
    }

    [Fact]
    public async Task AGuestPage_OffersTheStaticCopy_AndSaysWhenABoulderIsNotPublic_OrTheAddressIsOutOfReads()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var nobody = VisitorContentWorld.Nobody();
        var draft = await w.BoulderAsync(b => b.IsDraft = true);

        var prerender = await RenderAsync<BoulderDetail>(w, nobody, Route(w, w.BoulderId), interactive: false);
        var hidden = await RenderAsync<BoulderDetail>(w, nobody, Route(w, draft));
        var refused = await RenderAsync<WallDetail>(w, nobody, Route(w), budget: Substitute.For<IGuestReadBudget>());

        // The watch is on the page: its marker tells the browser where the static copy is when no circuit starts.
        Assert.Contains($"id=\"bw-public-fallback\" data-href=\"/public/walls/{w.Harness.WallId}/boulders/{w.BoulderId}\"", prerender.Html, StringComparison.Ordinal);
        Assert.Contains("This boulder isn't public.", hidden.Html, StringComparison.Ordinal);
        Assert.Contains("Too many page loads from this address", refused.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("All boulders", refused.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AWallThatCannotBeRead_SaysSo_InsteadOfLoadingForever()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await using (var db = w.Harness.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().ExecuteUpdateAsync(s => s.SetProperty(x => x.UnderMaintenance, true));
        }

        w.Harness.ActingUser = await w.VisitorBlockingAsync(w.Hidden);
        var page = await RenderAsync<WallDetail>(w, w.Harness.CurrentUser, Route(w));

        Assert.Contains("This wall isn't available.", page.Html, StringComparison.Ordinal);
        Assert.Contains("href=\"/home/choose\"", page.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Loading...", page.Html, StringComparison.Ordinal);
    }

    /// <summary>A member-only section loses its guest check only on purpose: the count is pinned per page.</summary>
    [Theory]
    [InlineData("WallDetail.razor", 3)]
    [InlineData("BoulderDetail.razor", 4)]
    public void EveryMemberOnlySection_StaysBehindTheGuestCheck(string page, int sections)
    {
        var markup = File.ReadAllText(Path.Combine(Root(), "src", "Blocwerk.Web", "Components", "Pages", "Walls", page));

        Assert.Equal(sections, markup.Split("@if (!IsPublicGuest").Length - 1);
    }

    // Both pages, without the ids Blazor hands out anew on each drawing.
    private static async Task<string> PagesAsync(VisitorContentWorld w, ICurrentUserService user)
    {
        var wall = await RenderAsync<WallDetail>(w, user, Route(w));
        var boulder = await RenderAsync<BoulderDetail>(w, user, Route(w, w.BoulderId));
        return Regex.Replace(wall.Html + boulder.Html, "[0-9a-f]{32}", "id");
    }

    private static string Root([CallerFilePath] string here = "") => new FileInfo(here).Directory!.Parent!.Parent!.Parent!.FullName;

    internal static Dictionary<string, object?> Route(VisitorContentWorld w, Guid? boulder = null) => boulder is null
        ? new() { [nameof(WallDetail.WallId)] = w.Harness.WallId }
        : new() { [nameof(BoulderDetail.WallId)] = w.Harness.WallId, [nameof(BoulderDetail.BoulderId)] = boulder };

    /// <summary>The real services of a rendered wall page; <see cref="GuestPageServices"/> stands in for the others.</summary>
    internal static IServiceCollection Given(VisitorContentWorld w, ICurrentUserService user, IGuestReadBudget? budget = null, string query = "")
    {
        var h = w.Harness;
        if (budget is null)
        {
            budget = Substitute.For<IGuestReadBudget>();
            budget.TryTake().Returns(true);
        }

        return new ServiceCollection().AddLogging().AddHttpContextAccessor().AddSingleton(TimeProvider.System)
            .AddSingleton(user).AddSingleton(budget)
            .AddSingleton(new PublicOnlyDbContextFactory(h.RootContextFactory, PublicWallsSwitch.On))
            .AddSingleton(h.RootContextFactory).AddSingleton<IDbContextFactory<BlocwerkDbContext>>(h.DbContextFactory)
            .AddSingleton<NavigationManager>(new OfflineClientViews.TestNavigation($"walls/{h.WallId}{query}")).AddSupplyValueFromQueryProvider()
            .AddCascadingValue(_ => (HttpContext)new DefaultHttpContext());
    }

    internal static async Task<(string Html, string[] Called)> RenderAsync<TPage>(
        VisitorContentWorld w, ICurrentUserService user, Dictionary<string, object?> parameters, bool interactive = true, IGuestReadBudget? budget = null,
        string query = "")
        where TPage : IComponent
    {
        var services = new GuestPageServices(Given(w, user, budget, query).BuildServiceProvider());
        await using var renderer = new InteractiveHtmlRenderer(services, interactive);
        var html = await renderer.RenderAsync<TPage>(parameters);
        return (html, services.Called.ToArray());
    }
}
