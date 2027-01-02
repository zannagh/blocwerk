// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Tests.EditorCopies;
using Blocwerk.Core.Tests.OfflineClientViews;
using Blocwerk.Core.Tests.PageReads;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Pages.Walls;
using Microsoft.AspNetCore.Components;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>What the wall page says above its photo follows a session that changes on its own: a visit runs out.</summary>
public sealed class WallViewerNoticeTests
{
    private const string Visiting = "visiting as a guest";

    [Fact]
    public async Task AVisitThatRanOut_IsNoLongerGreeted_AtTheNextRedraw()
    {
        using var w = await PageReadWorld.CreateAsync();
        var visit = VisitFixture.Visitor(w.World.Harness.WallId, DateTimeOffset.UtcNow.AddHours(1));
        // The page draws itself again only at its own address, which the other tests' base path does not give it.
        var services = new AtTheWall(w.Services(VisitorContentWorld.Nobody(), new CallLog(), visit), w.World.Harness.WallId);
        var route = ParameterView.FromDictionary(w.Route(boulder: false, shared: false));
        await using var renderer = new LivePageRenderer(services);
        await renderer.OpenAsync<WallDetail>(route);
        Assert.Contains(Visiting, (await renderer.ReadAsync()).Html, StringComparison.Ordinal);

        // As KioskContext answers once the time is up; the redraw is the page's own, with nothing read again.
        visit.VisitorWallId.Returns((Guid?)null);
        await renderer.GiveAsync(route);

        var html = (await renderer.ReadAsync()).Html;
        Assert.DoesNotContain(Visiting, html, StringComparison.Ordinal);
        Assert.Contains("Viewing as guest.", html, StringComparison.Ordinal);
    }

    private sealed class AtTheWall(IServiceProvider services, Guid wallId) : IServiceProvider
    {
        private readonly TestNavigation address = new($"walls/{wallId}", "http://localhost/");

        public object? GetService(Type type) => type == typeof(NavigationManager) ? address : services.GetService(type);
    }
}
