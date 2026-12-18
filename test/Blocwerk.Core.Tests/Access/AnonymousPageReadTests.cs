// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Kiosk;
using Blocwerk.Core.Visits;
using Blocwerk.Web.Components.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Access;

/// <summary>
/// What a signed-out visitor's pages read, with the anonymous mark set: every context refuses a save, so a page that
/// wrote anything would throw here. The visitor link page is rendered as it is served; the share page is too large to
/// render in this harness, so its share-token reads are run instead, on the same marked contexts.
/// </summary>
public sealed class AnonymousPageReadTests
{
    [Fact]
    public async Task TheVisitorLinkPage_RendersWithTheMarkSet_AndUsesNothingUp()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        var visits = new WallVisitService(h.DbContextFactory, h.CurrentUser, NullLogger<WallVisitService>.Instance);
        var link = await visits.CreateAsync(h.WallId);
        var before = await SnapshotAsync(h);
        h.DbContextFactory.AnonymousRequest = true;

        var html = await RenderVisitAsync(visits, link.Token);

        h.DbContextFactory.AnonymousRequest = false;
        Assert.Contains("Start visit", html, StringComparison.Ordinal);
        Assert.Equal(before, await SnapshotAsync(h));
    }

    [Fact]
    public async Task TheSharePagesReads_RunWithTheMarkSet_AndSaveNothing()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        await using (var db = h.CreateContext())
        {
            (await db.Walls.FirstAsync(w => w.Id == h.WallId)).ShareToken = "share-me";
            db.Boulders.Add(new Blocwerk.Core.Entities.Boulder { WallId = h.WallId, Name = "Open", CreatedByUserId = h.Owner.Id });
            await db.SaveChangesAsync();
        }

        var before = await SnapshotAsync(h);
        h.DbContextFactory.AnonymousRequest = true;

        var wall = await h.WallService.GetWallByShareTokenAsync("share-me");
        var setters = await h.WallService.GetBoulderSetterNamesAsync(h.WallId, "share-me");
        var tag = await h.WallService.GetPhotoTagAsync(h.WallId, "share-me");
        var photo = await h.WallService.GetPhotoByShareTokenAsync(h.WallId, "share-me");

        h.DbContextFactory.AnonymousRequest = false;
        Assert.NotNull(wall);
        Assert.NotNull(setters);
        Assert.Equal(tag is null, photo is null);
        Assert.Equal(before, await SnapshotAsync(h));
    }

    private static async Task<string> RenderVisitAsync(IWallVisitService visits, string token)
    {
        var services = new ServiceCollection();
        services.AddSingleton(visits);
        services.AddSingleton(new VisitGrantCookie(new EphemeralDataProtectionProvider()));
        services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = new DefaultHttpContext() });
        services.AddSingleton(Substitute.For<NavigationManager>());
        services.AddSingleton(Substitute.For<AntiforgeryStateProvider>());
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var parameters = ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(Visit.Token)] = token });
            return (await renderer.RenderComponentAsync<Visit>(parameters)).ToHtmlString();
        });
    }

    // Row counts of what a visit or a share read could touch, and the link's own state.
    private static async Task<string> SnapshotAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var links = await db.WallVisitLinks.AsNoTracking().OrderBy(l => l.Id).ToListAsync();
        return string.Join(
            "|",
            await db.WallChanges.CountAsync(),
            await db.ActivityLog.CountAsync(),
            await db.Walls.Where(w => w.Id == h.WallId).Select(w => w.Name + w.ShareToken).SingleAsync(),
            System.Text.Json.JsonSerializer.Serialize(links.Select(l => new { l.Id, l.RedeemedAt, l.ExpiresAt })));
    }
}
