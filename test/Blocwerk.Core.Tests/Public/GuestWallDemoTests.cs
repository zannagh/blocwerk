// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Public;
using Blocwerk.Web.Components.Pages.Walls;
using Blocwerk.Web.Components.Shared;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// The wall page as a demo for a guest of a public wall: what members who share allow is real, everything else is a
/// made-up row or a greyed-out look-alike, and nothing of anyone else reaches the page or the projection behind it.
/// </summary>
public sealed partial class GuestWallDemoTests
{
    // Activity, members, and four cells in each leaderboard row.
    private const int PlaceholderRows = GuestWallActivity.Rows + GuestWallPeople.Rows + (GuestWallPeople.Rows * 4);

    // The controls a guest may use: they move, search, sort and filter what is on the page, and none of them writes.
    private static readonly string[] ReadOnlyControls =
    [
        "class=\"dot", "class=\"stat clickable", "list-search-chip", "list-search-input", "list-search-close",
        "settings-card-summary", "filter-select", "grade-select", "class=\"tb-btn tb-toggle\"",
    ];

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AGuestsWallPage_IsADemo_WithNothingOfAnyoneWhoDoesNotShare(bool signedIn)
    {
        using var w = await WorldAsync();
        var h = w.Harness;
        var user = VisitorContentWorld.Nobody();
        if (signedIn)
        {
            h.ActingUser = await w.VisitorBlockingAsync(w.Hidden);
            user = h.CurrentUser;
        }

        var (html, called) = await GuestPageRenderTests.RenderAsync<WallDetail>(w, user, GuestPageRenderTests.Route(w));

        // The banner and its way in, for both kinds of guest.
        Assert.Contains(GuestWallBanner.Text, html, StringComparison.Ordinal);
        Assert.Contains(
            signedIn ? $"href=\"/walls/{h.WallId}/request-access\">Request access</a>" : $"href=\"/account/login?returnUrl=%2Fwalls%2F{h.WallId}\">Sign in</a>",
            Regex.Replace(html, " b-[a-z0-9]+(=\"\")?", string.Empty),
            StringComparison.Ordinal);

        // Who shares is named: as a member and on what they did on a public boulder, alone.
        Assert.Contains($"{w.Sharing.DisplayName} commented on a boulder", html, StringComparison.Ordinal);
        Assert.Equal(1, Count(html, "class=\"member-row\""));
        Assert.DoesNotContain("logged an attempt", html, StringComparison.Ordinal);
        Assert.DoesNotContain($"{w.Sharing.DisplayName} removed", html, StringComparison.Ordinal);
        Assert.Equal(1, Count(html, "class=\"activity-row\""));

        // Nobody else is there, under any name, id or number.
        foreach (var secret in new[]
                 {
                     w.Hidden.DisplayName, w.Hidden.Id.ToString(), w.Sharing.Id.ToString(), h.Owner.Id.ToString(),
                     "secret-share", "secret-invite", "/shared/", "/join/", "/visit/", "/profile/", "/api/users/",
                 })
        {
            Assert.DoesNotContain(secret, html, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(PlaceholderRows, Count(html, "class=\"ph-row"));

        // Four pages: climate and gallery are not built, and have no dot.
        Assert.Equal(4, Count(html, "class=\"wall-page "));
        Assert.Equal(4, Count(html, "class=\"dot "));

        // Invite, Visit and "+ New" are plain disabled buttons, and no enabled control writes.
        Assert.Matches("<button[^>]*class=\"btn-secondary wall-invite\"[^>]* disabled[^>]*>Invite</button>", html);
        Assert.Matches("<button[^>]*class=\"btn-secondary wall-visit\"[^>]* disabled[^>]*>Visit</button>", html);
        Assert.Matches("<button[^>]*class=\"btn-add-boulder guest-new\"[^>]* disabled", html);
        Assert.DoesNotContain("<form", html, StringComparison.OrdinalIgnoreCase);
        var outside = FieldsetDisabled().Replace(html, string.Empty);
        Assert.DoesNotContain("<fieldset", outside, StringComparison.Ordinal);
        var enabled = Control().Matches(outside).Select(m => m.Value)
            .Where(tag => !tag.Contains(" disabled", StringComparison.Ordinal) && !ReadOnlyControls.Any(c => tag.Contains(c, StringComparison.Ordinal)));
        Assert.Empty(enabled);
        Assert.All(called, c => Assert.True(c.StartsWith("IKioskContext.", StringComparison.Ordinal) || c.StartsWith("IJSRuntime.", StringComparison.Ordinal), c));
    }

    [Fact]
    public async Task TwoWallsWithDifferentMemberCounts_ShowTheSamePlaceholderRows()
    {
        using var small = await VisitorContentWorld.CreateAsync();
        using var large = await VisitorContentWorld.CreateAsync();
        for (var i = 0; i < 7; i++)
        {
            await large.Harness.AddMemberAsync($"crowd-{i}@test", WallRole.Member);
        }

        var nobody = VisitorContentWorld.Nobody();
        var a = (await GuestPageRenderTests.RenderAsync<WallDetail>(small, nobody, GuestPageRenderTests.Route(small))).Html;
        var b = (await GuestPageRenderTests.RenderAsync<WallDetail>(large, nobody, GuestPageRenderTests.Route(large))).Html;

        Assert.Equal(PlaceholderRows, Count(a, "class=\"ph-row"));
        Assert.Equal(PlaceholderRows, Count(b, "class=\"ph-row"));
        Assert.Equal(Count(a, "class=\"member-row\""), Count(b, "class=\"member-row\""));
        Assert.DoesNotContain("crowd-", b, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AGuestBrowsesTheBoulders_ByStyle_WithSearch_AndWithoutAFifthPage()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var dynamic = await w.BoulderAsync(b =>
        {
            b.Name = "Leap";
            b.Styles = BoulderStyle.Dynamic;
        });
        var nobody = VisitorContentWorld.Nobody();
        var route = GuestPageRenderTests.Route(w);

        var all = (await GuestPageRenderTests.RenderAsync<WallDetail>(w, nobody, route, query: "?style=all&view=boulders")).Html;
        var styled = (await GuestPageRenderTests.RenderAsync<WallDetail>(w, nobody, route, query: $"?style={BoulderStyles.Slug(BoulderStyle.Dynamic)}&view=boulders")).Html;
        var details = (await GuestPageRenderTests.RenderAsync<WallDetail>(w, nobody, route, query: "?view=details")).Html;

        Assert.Equal(2, Count(all, "class=\"boulder-card\""));
        Assert.Contains("list-search-chip", all, StringComparison.Ordinal);
        Assert.Contains("aria-controls=\"boulder-filter-panel\"", all, StringComparison.Ordinal);
        Assert.Matches("<button[^>]*class=\"btn-add-boulder guest-new\"[^>]* disabled", all);
        Assert.Equal(1, Count(styled, "class=\"boulder-card\""));
        Assert.Contains($"/boulders/{dynamic}", styled, StringComparison.Ordinal);
        Assert.Matches("class=\"dot active\"[^>]*aria-label=\"Page 4\"", all);

        // The members' fifth page is not a guest's: its address opens the wall itself.
        Assert.Matches("class=\"dot active\"[^>]*aria-label=\"Page 3\"", details);
    }

    [Fact]
    public async Task TheGuestProjection_HoldsTheSharingMembers_AndNobodyElse()
    {
        using var w = await WorldAsync();
        var h = w.Harness;
        var reader = new PublicGuestReader(
            new PublicOnlyDbContextFactory(h.RootContextFactory, PublicWallsSwitch.On), h.RootContextFactory, VisitorContentWorld.Nobody(), Substitute.For<IKioskContext>());

        var page = await reader.ReadAsync(h.WallId);
        var before = await reader.StampAsync(h.WallId);
        await w.SetSharingAsync(w.Sharing.Id, false);

        Assert.NotNull(page);
        Assert.Equal([w.Sharing.DisplayName], page.People.Members);
        Assert.Equal(ActivityType.CommentAdded, Assert.Single(page.People.Activity).Type);
        var state = JsonSerializer.Serialize(page.People);
        Assert.DoesNotContain(w.Hidden.DisplayName, state, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(w.Hidden.Id.ToString(), state, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(w.Sharing.Id.ToString(), state, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(page.Wall.Members);
        Assert.Equal(Guid.Empty, page.Wall.OwnerId);
        Assert.Null(page.Wall.ShareToken);
        Assert.Null(page.Wall.JoinToken);

        // Who stops sharing is gone with the next read, and the watching page is told: the stamp changes.
        Assert.NotEqual(before, await reader.StampAsync(h.WallId));
        var after = await PublicGuestPeople.LoadAsync(h.RootContextFactory.CreateDbContext(), h.WallId);
        Assert.Empty(after.Members);
        Assert.Empty(after.Activity);
    }

    /// <summary>The guest parts are drawn, not wired: nothing in them can load or write, and the wall page mounts them for a guest only.</summary>
    [Fact]
    public void TheGuestParts_HaveNoServiceAndNoHandler_AndAreMountedForGuestsOnly()
    {
        var web = Path.Combine(Root(), "src", "Blocwerk.Web", "Components");
        var parts = Directory.GetFiles(Path.Combine(web, "Pages", "Walls"), "Guest*.razor").Append(Path.Combine(web, "Shared", "PlaceholderRow.razor")).ToList();

        Assert.Equal(8, parts.Count);
        foreach (var part in parts)
        {
            var source = File.ReadAllText(part);
            Assert.DoesNotContain("@inject", source, StringComparison.Ordinal);
            Assert.DoesNotContain("@on", source, StringComparison.Ordinal);
            Assert.DoesNotContain("@bind", source, StringComparison.Ordinal);
            Assert.DoesNotContain("<form", source, StringComparison.Ordinal);
        }

        var mounted = File.ReadAllLines(Path.Combine(web, "Pages", "Walls", "WallDetail.razor")).Where(l => l.Contains("<Guest", StringComparison.Ordinal)).ToList();
        Assert.Equal(8, mounted.Count);
        Assert.All(mounted, l => Assert.StartsWith("@if (IsPublicGuest) { <Guest", l.TrimStart(), StringComparison.Ordinal));
        Assert.Equal(PlaceholderRow.Note, "Visible to members of this wall");
    }

    private static async Task<VisitorContentWorld> WorldAsync()
    {
        var w = await VisitorContentWorld.CreateAsync();
        await using var db = w.Harness.CreateContext();
        var wall = await db.Walls.SingleAsync();
        wall.ShareToken = "secret-share";
        wall.JoinToken = "secret-invite";
        var draft = new Boulder { WallId = wall.Id, Name = "Draft", CreatedByUserId = w.Sharing.Id, IsDraft = true };
        db.Add(draft);
        db.AddRange(
            Entry(w, w.Sharing, ActivityType.CommentAdded, w.BoulderId),
            Entry(w, w.Hidden, ActivityType.CommentAdded, w.BoulderId),
            Entry(w, w.Harness.Owner, ActivityType.BoulderCreated, w.BoulderId),
            Entry(w, w.Sharing, ActivityType.AttemptLogged, w.BoulderId),
            Entry(w, w.Sharing, ActivityType.BoulderCreated, draft.Id),
            Entry(w, w.Sharing, ActivityType.MemberRemoved, null, w.Hidden.Id),
            Entry(w, w.Sharing, ActivityType.WallMadePublic, null));
        await db.SaveChangesAsync();
        return w;
    }

    private static ActivityLogEntry Entry(VisitorContentWorld w, User by, ActivityType type, Guid? boulder, Guid? about = null) =>
        new() { WallId = w.Harness.WallId, UserId = by.Id, Type = type, BoulderId = boulder, SubjectUserId = about };

    private static int Count(string html, string part) => html.Split(part).Length - 1;

    private static string Root([CallerFilePath] string here = "") => new FileInfo(here).Directory!.Parent!.Parent!.Parent!.FullName;

    [GeneratedRegex("<fieldset[^>]* disabled[^>]*>.*?</fieldset>", RegexOptions.Singleline)]
    private static partial Regex FieldsetDisabled();

    [GeneratedRegex("<(button|input|select|textarea)\\b[^>]*>")]
    private static partial Regex Control();
}
