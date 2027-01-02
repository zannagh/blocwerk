// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Public;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.PageReads;

/// <summary>The public wall of <see cref="VisitorContentWorld"/> with two panels side by side and a boulder across them.</summary>
internal sealed class PageReadWorld : IDisposable
{
    public const string ShareToken = "share-token-of-the-wall";

    private PageReadWorld(VisitorContentWorld world) => World = world;

    public VisitorContentWorld World { get; }

    public User Member { get; private set; } = null!;

    public User Guest { get; private set; } = null!;

    public static async Task<PageReadWorld> CreateAsync()
    {
        var world = new PageReadWorld(await VisitorContentWorld.CreateAsync());
        var h = world.World.Harness;
        world.Member = world.World.Sharing;
        world.Guest = await h.AddMemberAsync("guest@test", WallRole.Guest);
        await using var db = h.CreateContext();
        (await db.Walls.SingleAsync()).ShareToken = ShareToken;
        foreach (var col in new[] { 0, 1 })
        {
            var panel = new WallPanel { WallId = h.WallId, Col = col, Row = 0, Photo = [1], PhotoContentType = "image/jpeg", Generation = 1 };
            var hold = new Hold { WallId = h.WallId, WallPanelId = panel.Id, Generation = 0, X = 0.4, Y = 0.5, Radius = 0.03 };
            db.WallPanels.Add(panel);
            db.Holds.Add(hold);
            db.BoulderHolds.Add(new BoulderHold { BoulderId = world.World.BoulderId, HoldId = hold.Id, Type = HoldType.Normal });
        }

        await db.SaveChangesAsync();
        return world;
    }

    /// <summary>The real services behind a rendered page, for the given viewer.</summary>
    public IServiceProvider Services(
        ICurrentUserService user, CallLog log, IKioskContext? kiosk = null, string query = "", Action<IServiceCollection>? add = null)
    {
        var h = World.Harness;
        var styles = Substitute.For<IWallStyleService>();
        styles.GetCatalogAsync(default).ReturnsForAnyArgs(BoulderStyleCatalog.BuiltIn);
        var given = GuestPageRenderTests.Given(World, user, query: query)
            .AddSingleton(styles)
            .AddSingleton<IWallService>(new WallService(h.DbContextFactory, user, h.HoldDetection, h.ActivityLog, NullLogger<WallService>.Instance, kiosk))
            .AddSingleton<IBoulderService>(new BoulderService(h.DbContextFactory, user, h.ActivityLog, NullLogger<BoulderService>.Instance, kiosk))
            .AddSingleton<IAttemptService>(new AttemptService(h.DbContextFactory, user, NullLogger<AttemptService>.Instance))
            .AddSingleton<IBoulderFeedbackService>(new BoulderFeedbackService(h.DbContextFactory, user, NullLogger<BoulderFeedbackService>.Instance, kiosk))
            .AddSingleton<IGradeDisputeReader>(new GradeDisputeReader(h.DbContextFactory, user))
            .AddSingleton<IGradeVoteService>(new GradeVoteService(h.DbContextFactory, user, NullLogger.Instance))
            .AddSingleton<ICommentService>(new CommentService(h.DbContextFactory, user, h.ActivityLog, NullLogger<CommentService>.Instance, kioskContext: kiosk))
            .AddSingleton<IBetaVideoService>(World.VideosFor(h.Owner))
            .AddSingleton<IWallPanelService>(new WallPanelService(
                h.DbContextFactory, user, h.HoldDetection, Substitute.For<IHoldOverlapMatcher>(), NullLogger<WallPanelService>.Instance, kiosk))
            .AddSingleton(h.WallHoldTypes);
        if (kiosk is not null)
        {
            given.AddSingleton(kiosk);
        }

        add?.Invoke(given);
        return new LoggedServices(given.BuildServiceProvider(), log);
    }

    /// <summary>The route of the wall page, or of the boulder page; with the share token as a share link has it.</summary>
    public Dictionary<string, object?> Route(bool boulder, bool shared)
    {
        var route = GuestPageRenderTests.Route(World, boulder ? World.BoulderId : null);
        if (shared)
        {
            route["ShareToken"] = ShareToken;
        }

        return route;
    }

    public void Dispose() => World.Dispose();
}
