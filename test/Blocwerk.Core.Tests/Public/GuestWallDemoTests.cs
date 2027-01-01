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
    // The controls a guest may use: they move, search, sort and filter what is on the page, and none of them writes.
    private static readonly string[] ReadOnlyControls =
    [
        "class=\"dot", "class=\"stat clickable", "class=\"btn-primary guest-all-boulders\"", "list-search-chip", "list-search-input", "list-search-close",
        "settings-card-summary", "filter-select", "grade-select", "class=\"tb-btn tb-toggle\"", "class=\"visitor-pill-close\"", "data-visitor=",
    ];

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AGuestsWallPage_IsADemo_WithNobodyByNameWhoDoesNotShare(bool signedIn)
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
        Assert.Contains(signedIn ? GuestWallBanner.SignedInText : GuestWallBanner.Text, html, StringComparison.Ordinal);
        Assert.Contains(
            signedIn ? $"href=\"/walls/{h.WallId}/request-access\">Request access</a>" : $"href=\"/account/login?returnUrl=%2Fwalls%2F{h.WallId}\">Sign in</a>",
            Regex.Replace(html, " b-[a-z0-9]+(=\"\")?", string.Empty),
            StringComparison.Ordinal);

        // Who shares is named: as a member and on what they did on a public boulder, alone. The others' rows stand under made-up names.
        Assert.Contains($"{w.Sharing.DisplayName} commented on", html, StringComparison.Ordinal);
        Assert.Equal(1, Count(html, "class=\"member-row\""));
        Assert.DoesNotContain("logged an attempt", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<time", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Pick a tool", html, StringComparison.Ordinal);
        Assert.Contains("Tap a hold to see its name.", html, StringComparison.Ordinal);
        Assert.Contains($"href=\"/walls/{h.WallId}/inventory\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain($"{w.Sharing.DisplayName} removed", html, StringComparison.Ordinal);
        Assert.Equal(3, Count(html, "class=\"activity-row\""));

        // Nobody else is there by name, id or number.
        foreach (var secret in new[]
                 {
                     w.Hidden.DisplayName, w.Hidden.Id.ToString(), w.Sharing.Id.ToString(), h.Owner.Id.ToString(),
                     "secret-share", "secret-invite", "/shared/", "/join/", "/visit/", "/profile/", "/api/users/",
                 })
        {
            Assert.DoesNotContain(secret, html, StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain("ph-row", html, StringComparison.Ordinal);

        // Four pages: climate and gallery are not built, and have no dot.
        Assert.Equal(4, Count(html, "class=\"wall-page "));
        Assert.Equal(4, Count(html, "class=\"dot "));

        // The page they arrive on says which wall it is, what went on there and where the boulders are; the settings page does not repeat it.
        var pages = html.Split("class=\"wall-page ");
        Assert.Matches("<h1[^>]*class=\"guest-wall-name\"[^>]*>" + Regex.Escape(await NameAsync(h)) + "</h1>", pages[3]);
        Assert.Contains("Latest activity", pages[3], StringComparison.Ordinal);
        Assert.Contains(">All boulders</button>", pages[3], StringComparison.Ordinal);
        Assert.Contains(signedIn ? GuestWallBanner.SignedInText : GuestWallBanner.Text, pages[3], StringComparison.Ordinal);
        Assert.Contains(signedIn ? GuestWallBanner.SignedInText : GuestWallBanner.Text, pages[1], StringComparison.Ordinal);
        Assert.DoesNotContain("class=\"activity-row\"", pages[1], StringComparison.Ordinal);

        // Nothing a guest can never use stands in the first row; "+ New" is a plain disabled button, and no enabled control writes.
        Assert.DoesNotContain("wall-invite", html, StringComparison.Ordinal);
        Assert.DoesNotContain("wall-visit", html, StringComparison.Ordinal);
        Assert.Matches(signedIn ? "<button[^>]*class=\"btn-add-boulder guest-new\"[^>]* disabled" : "<button[^>]*class=\"btn-add-boulder visitor-new\"[^>]* data-visitor=\"add\"", html);
        Assert.DoesNotContain("<form", html, StringComparison.OrdinalIgnoreCase);
        // The page is live here: UntilLive's group is on and holds nothing back. Only its opening tag goes, what is in it is looked at.
        var outside = FieldsetDisabled().Replace(LiveGroup().Replace(html, string.Empty), string.Empty);
        Assert.DoesNotContain("<fieldset", outside, StringComparison.Ordinal);
        var enabled = Control().Matches(outside).Select(m => m.Value)
            .Where(tag => !tag.Contains(" disabled", StringComparison.Ordinal) && !ReadOnlyControls.Any(c => tag.Contains(c, StringComparison.Ordinal)));
        Assert.Empty(enabled);
        Assert.All(called, c => Assert.True(c.StartsWith("IKioskContext.", StringComparison.Ordinal) || c.StartsWith("IJSRuntime.", StringComparison.Ordinal), c));
    }

    [Fact]
    public async Task AWallWithoutBoulders_DoesNotAskAGuestToCreateOne()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await using (var db = w.Harness.CreateContext())
        {
            await db.Boulders.ExecuteDeleteAsync();
        }

        var html = (await GuestPageRenderTests.RenderAsync<WallDetail>(w, VisitorContentWorld.Nobody(), GuestPageRenderTests.Route(w), query: "?style=all&view=boulders")).Html;

        Assert.Contains("No boulders yet.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Create your first boulder", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Add holds to the wall first", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TwoWallsWithDifferentMemberCounts_DoNotTellHowManyThereAre()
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

        Assert.Contains(GuestNote.Members.Replace("'", "&#x27;", StringComparison.Ordinal), a, StringComparison.Ordinal);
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
        Assert.Matches("<button[^>]*class=\"btn-add-boulder visitor-new\"[^>]* data-visitor=\"add\"", all);
        Assert.Equal(1, Count(styled, "class=\"boulder-card\""));
        Assert.Contains($"/boulders/{dynamic}", styled, StringComparison.Ordinal);
        Assert.Matches("class=\"dot active\"[^>]*aria-label=\"Page 4\"", all);

        // The members' fifth page is not a guest's: its address opens the wall itself.
        Assert.Matches("class=\"dot active\"[^>]*aria-label=\"Page 3\"", details);
    }

    [Fact]
    public async Task TheGuestProjection_NamesTheSharingMembers_AndNobodyElse()
    {
        using var w = await WorldAsync();
        var h = w.Harness;
        var reader = new PublicGuestReader(
            new PublicOnlyDbContextFactory(h.RootContextFactory, PublicWallsSwitch.On), h.RootContextFactory, VisitorContentWorld.Nobody(), Substitute.For<IKioskContext>());

        var page = await reader.ReadAsync(h.WallId);
        var before = await reader.StampAsync(h.WallId);

        // The page carries the stamp it was read under: the watch compares with it from its first check on.
        Assert.Equal(before, page!.Stamp);
        await w.SetSharingAsync(w.Sharing.Id, false);

        Assert.NotNull(page);
        Assert.Equal([w.Sharing.DisplayName], page.People.Members);
        Assert.Equal(3, page.People.Activity.Count);
        var row = Assert.Single(page.People.Activity, a => !a.Person.MadeUp);
        Assert.Equal(ActivityType.CommentAdded, row.Type);
        Assert.Equal(DateOnly.FromDateTime(DateTime.UtcNow), row.On);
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
        var after = (await reader.ReadAsync(h.WallId))!.People;
        Assert.Empty(after.Members);
        Assert.Equal(2, after.Activity.Count);
        Assert.All(after.Activity, a => Assert.True(a.Person.MadeUp));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASignedInGuest_IsNotShownASharerTheyBlocked_NorOneWhoBlockedThem(bool viewerBlocks)
    {
        using var w = await WorldAsync();
        var h = w.Harness;
        var viewer = await w.VisitorBlockingAsync(w.Hidden);
        var stranger = await w.VisitorBlockingAsync(w.Hidden);
        await using (var db = h.CreateContext())
        {
            db.UserBlocks.Add(viewerBlocks
                ? new UserBlock { BlockerId = viewer.Id, BlockedId = w.Sharing.Id }
                : new UserBlock { BlockerId = w.Sharing.Id, BlockedId = viewer.Id });
            await db.SaveChangesAsync();
        }

        h.ActingUser = viewer;
        var (html, _) = await GuestPageRenderTests.RenderAsync<WallDetail>(w, h.CurrentUser, GuestPageRenderTests.Route(w));
        var others = await GuestKit.PeopleAsync(w, stranger.Id);

        Assert.DoesNotContain(w.Sharing.DisplayName, html, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, Count(html, "class=\"member-row\""));
        Assert.Equal(2, Count(html, "class=\"activity-row\""));
        Assert.DoesNotContain("ph-row", html, StringComparison.Ordinal);

        // The block is the viewer's own: another signed-in guest still sees the sharer.
        Assert.Single(others.Members);
        Assert.Single(others.Activity, a => !a.Person.MadeUp);
    }

    /// <summary>One sharer's row, lost again by each thing that must hide it. Every case fails when its filter goes.</summary>
    [Theory]
    [InlineData("none", 1, 1)]
    [InlineData("left the wall", 0, 0)]
    [InlineData("suspended", 0, 0)]
    [InlineData("boulder archived", 1, 0)]
    [InlineData("about a second person", 1, 0)]
    [InlineData("comment deleted", 1, 0)]
    public async Task ASharersRow_IsGone_WhenTheyLeave_AreSuspended_OrItsBoulderOrCommentIs(string change, int members, int rows)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var h = w.Harness;
        await w.CommentAsync(w.Sharing, "shared-comment");
        await using (var db = h.CreateContext())
        {
            var entry = Entry(w, w.Sharing, ActivityType.CommentAdded, w.BoulderId);
            db.Add(entry);
            await db.SaveChangesAsync();
            switch (change)
            {
                case "left the wall":
                    await db.WallMembers.Where(m => m.WallId == h.WallId && m.UserId == w.Sharing.Id).ExecuteDeleteAsync();
                    break;
                case "suspended":
                    await db.Users.Where(u => u.Id == w.Sharing.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SuspendedAt, DateTimeOffset.UtcNow));
                    break;
                case "boulder archived":
                    await db.Boulders.Where(b => b.Id == w.BoulderId).ExecuteUpdateAsync(s => s.SetProperty(b => b.IsArchived, true));
                    break;
                case "about a second person":
                    await db.ActivityLog.Where(a => a.Id == entry.Id).ExecuteUpdateAsync(s => s.SetProperty(a => a.SubjectUserId, w.Hidden.Id));
                    break;
                case "comment deleted":
                    await db.BoulderComments.Where(c => c.UserId == w.Sharing.Id).ExecuteDeleteAsync();
                    break;
            }
        }

        var people = await GuestKit.PeopleAsync(w);

        Assert.Equal(members, people.Members.Count);
        Assert.Equal(rows, people.Activity.Count);
    }

    /// <summary>The guest parts are drawn, not wired: nothing in them can load or write, and the wall page mounts them for a guest only.</summary>
    [Fact]
    public void TheGuestParts_HaveNoServiceAndNoHandler_AndAreMountedForGuestsOnly()
    {
        var web = Path.Combine(Root(), "src", "Blocwerk.Web", "Components");
        var parts = Directory.GetFiles(Path.Combine(web, "Pages", "Walls"), "Guest*.razor").ToList();

        Assert.Equal(9, parts.Count);
        foreach (var part in parts)
        {
            var source = File.ReadAllText(part);
            Assert.DoesNotContain("@inject", source, StringComparison.Ordinal);
            Assert.DoesNotContain("@on", source, StringComparison.Ordinal);
            Assert.DoesNotContain("@bind", source, StringComparison.Ordinal);
            Assert.DoesNotContain("<form", source, StringComparison.Ordinal);
        }

        var mounted = Directory.GetFiles(Path.Combine(web, "Pages", "Walls", "WallPage"), "*.razor")
            .Prepend(Path.Combine(web, "Pages", "Walls", "WallDetail.razor"))
            .SelectMany(File.ReadAllLines).Where(l => l.Contains("<Guest", StringComparison.Ordinal)).ToList();
        Assert.Equal(8, mounted.Count);
        Assert.All(mounted, l => Assert.StartsWith("@if (IsPublicGuest) { <Guest", l.TrimStart(), StringComparison.Ordinal));

        var onBoulder = Directory.GetFiles(Path.Combine(web, "Pages", "Walls", "BoulderPage"), "*.razor")
            .Prepend(Path.Combine(web, "Pages", "Walls", "BoulderDetail.razor"))
            .SelectMany(File.ReadAllLines).Where(l => l.Contains("<Guest", StringComparison.Ordinal)).ToList();
        Assert.Equal(4, onBoulder.Count);
        Assert.All(onBoulder, l => Assert.Contains("if (IsPublicGuest) { <Guest", l, StringComparison.Ordinal));
    }

    private static async Task<string> NameAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return await db.Walls.IgnoreQueryFilters().Where(w => w.Id == h.WallId).Select(w => w.Name).SingleAsync();
    }

    private static async Task<VisitorContentWorld> WorldAsync()
    {
        var w = await VisitorContentWorld.CreateAsync();
        await GuestKit.ShowCommentsFromAsync(w, DateTimeOffset.UtcNow.AddDays(-3));
        await using var db = w.Harness.CreateContext();
        var wall = await db.Walls.SingleAsync();
        wall.ShareToken = "secret-share";
        wall.JoinToken = "secret-invite";
        var draft = new Boulder { WallId = wall.Id, Name = "Draft", CreatedByUserId = w.Sharing.Id, IsDraft = true };
        db.Add(draft);
        db.Add(new BoulderComment { BoulderId = w.BoulderId, UserId = w.Sharing.Id, Text = "shared-comment" });
        db.Add(new BoulderComment { BoulderId = w.BoulderId, UserId = w.Hidden.Id, Text = "hidden-comment" });
        db.AddRange(
            Entry(w, w.Sharing, ActivityType.CommentAdded, w.BoulderId),
            Entry(w, w.Hidden, ActivityType.CommentAdded, w.BoulderId),
            Entry(w, w.Harness.Owner, ActivityType.BoulderCreated, w.BoulderId),
            Entry(w, w.Sharing, ActivityType.AttemptLogged, w.BoulderId),
            Entry(w, w.Sharing, ActivityType.BoulderCreated, draft.Id),
            Entry(w, w.Sharing, ActivityType.MemberRemoved, null, w.Hidden.Id),
            new ActivityLogEntry { WallId = w.Harness.WallId, UserId = w.Sharing.Id, Type = ActivityType.WallMadePublic, Timestamp = DateTimeOffset.UtcNow.AddDays(-2) });
        await db.SaveChangesAsync();
        return w;
    }

    private static ActivityLogEntry Entry(VisitorContentWorld w, User by, ActivityType type, Guid? boulder, Guid? about = null) =>
        new() { WallId = w.Harness.WallId, UserId = by.Id, Type = type, BoulderId = boulder, SubjectUserId = about };

    private static int Count(string html, string part) => html.Split(part).Length - 1;

    private static string Root([CallerFilePath] string here = "") => new FileInfo(here).Directory!.Parent!.Parent!.Parent!.FullName;

    [GeneratedRegex("<fieldset class=\"until-live\"(?![^>]* disabled)[^>]*>")]
    private static partial Regex LiveGroup();

    [GeneratedRegex("<fieldset[^>]* disabled[^>]*>.*?</fieldset>", RegexOptions.Singleline)]
    private static partial Regex FieldsetDisabled();

    [GeneratedRegex("<(button|input|select|textarea)\\b[^>]*>")]
    private static partial Regex Control();
}
