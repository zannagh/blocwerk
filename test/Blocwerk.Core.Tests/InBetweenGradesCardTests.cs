// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Capture.Scan.Progress;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Pages.Walls;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>Who finds the "Grades" card on the wall page: the people the service lets change it, moderators included.</summary>
public sealed class InBetweenGradesCardTests
{
    private const string Card = "<h2>Grades</h2>";
    private const string AdminsCard = "<h2>Wall Settings</h2>";

    [Theory]
    [InlineData(WallRole.Guest, false, false)]
    [InlineData(WallRole.Member, false, false)]
    [InlineData(WallRole.Moderator, true, false)]
    [InlineData(WallRole.Admin, true, true)]
    public async Task TheCard_IsThereForModeratorsToo(WallRole role, bool card, bool adminsCard)
    {
        await using var f = new CircuitCacheFixture();
        var h = f.Harness;
        await h.SeedWallAsync();
        h.ActingUser = await h.AddMemberAsync("someone@test", role);

        var html = await RenderWallAsync(f);

        Assert.Equal((card, adminsCard), (html.Contains(Card, StringComparison.Ordinal), html.Contains(AdminsCard, StringComparison.Ordinal)));
    }

    /// <summary>The wizard has the page to itself: neither this card nor the admins' other ones stand beside it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhileTheUpdateWizardIsOpen_TheCardsAreHidden(bool open)
    {
        await using var f = new CircuitCacheFixture();
        await f.Harness.SeedWallAsync();
        var session = OpenSession(f.Harness.WallId);
        var sessions = Substitute.For<IWallUpdateSessionService>();
        sessions.GetOpenSessionAsync(f.Harness.WallId).ReturnsForAnyArgs(session);

        var html = await RenderWallAsync(f, sessions, open ? $"?update=review&session={session.Id}" : string.Empty);

        Assert.Contains(AdminsCard, html, StringComparison.Ordinal);
        foreach (var title in new[] { "Grades", "Wall Shape", "Boulder styles", "Hold types", "Linked holds", "API key", "Kiosk Registration" })
        {
            Assert.Equal(!open, html.Contains($"<h2>{title}</h2>", StringComparison.Ordinal));
        }
    }

    private static WallUpdateSessionInfo OpenSession(Guid wallId) => new(
        Guid.NewGuid(), wallId, StagedGeneration: 1, default, NeighbourIndex: 0, DateTimeOffset.UtcNow, null, null, DateTimeOffset.UtcNow, null, null);

    internal static async Task<string> RenderWallAsync(
        CircuitCacheFixture f, IWallUpdateSessionService? sessions = null, string query = "", IScanProgressService? scans = null)
    {
        var h = f.Harness;
        var budget = Substitute.For<IGuestReadBudget>();
        budget.TryTake().Returns(true);
        var activity = Substitute.For<IActivityLogService>();
        activity.GetWallActivityAsync(default, default).ReturnsForAnyArgs(([], 0));
        var given = new ServiceCollection().AddLogging().AddHttpContextAccessor().AddSingleton(TimeProvider.System)
            .AddSingleton<ICurrentUserService>(h.CurrentUser).AddSingleton(budget).AddSingleton(f.Cache)
            .AddSingleton<IWallService>(h.WallService).AddSingleton<IBoulderService>(h.BoulderService)
            .AddSingleton<IGradeDisputeReader>(new GradeDisputeReader(h.DbContextFactory, h.CurrentUser))
            .AddSingleton(sessions ?? Substitute.For<IWallUpdateSessionService>()).AddSingleton(scans ?? Substitute.For<IScanProgressService>())
            .AddSingleton(h.FeedbackService).AddSingleton(h.KioskService).AddSingleton(h.WallHoldTypes).AddSingleton(activity)
            .AddSingleton<IWallStyleService>(new WallStyleService(
                h.DbContextFactory, h.CurrentUser, Substitute.For<IKioskContext>(), NullLogger<WallStyleService>.Instance))
            .AddSingleton(new PublicOnlyDbContextFactory(h.RootContextFactory, PublicWallsSwitch.On))
            .AddSingleton(h.RootContextFactory).AddSingleton<IDbContextFactory<BlocwerkDbContext>>(h.DbContextFactory)
            // The page draws itself again only at its own address.
            .AddSingleton<NavigationManager>(new OfflineClientViews.TestNavigation($"walls/{h.WallId}{query}", "http://localhost/")).AddSupplyValueFromQueryProvider()
            .AddCascadingValue(_ => (HttpContext)new DefaultHttpContext())
            .BuildServiceProvider();
        await using var renderer = new InteractiveHtmlRenderer(new GuestPageServices(given), interactive: true);
        return await renderer.RenderAsync<WallDetail>(new() { [nameof(WallDetail.WallId)] = h.WallId });
    }
}
