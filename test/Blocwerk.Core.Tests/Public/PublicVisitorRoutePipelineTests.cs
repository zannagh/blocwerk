// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// A visit's comments and videos, and a clip's bytes and poster, through authentication and the app's own authorization
/// (<see cref="PublicReadPipeline"/>). A visitor with no token reaches the visit routes only while the instance runs
/// public walls, and a private wall gives them nothing. On the clip routes only a read that takes the visitor's path (no
/// token, or one that opens nothing) is counted by the per-address read limit, before that path reads anything; a share link's viewer, a kiosk tablet and a member are not, and with
/// the instance switch off nobody is and no visitor query runs.
/// </summary>
public sealed class PublicVisitorRoutePipelineTests
{
    private const int Burst = 2;

    [Fact]
    public async Task AVisitor_ReadsAVisitsCommentsAndVideos_OfAPublicWall_AndNothingOfAPrivateOne()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await using var server = await ServerAsync(w, PublicWallsSwitch.On, VisitorContentWorld.Nobody(), burst: 100);
        var visit = Uri.EscapeDataString(w.NewVisit());
        var comments = $"/api/walls/{w.Harness.WallId}/visits/{visit}/boulders/{w.BoulderId}/comments";
        var videos = $"/api/walls/{w.Harness.WallId}/visits/{visit}/boulders/{w.BoulderId}/videos";

        using var openComments = await server.Client.GetAsync(comments);
        using var openVideos = await server.Client.GetAsync(videos);
        await w.SetPublicAsync(false);
        using var closedComments = await server.Client.GetAsync(comments);
        using var closedVideos = await server.Client.GetAsync(videos);

        Assert.Equal(HttpStatusCode.OK, openComments.StatusCode);
        Assert.Equal(HttpStatusCode.OK, openVideos.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, closedComments.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, closedVideos.StatusCode);
    }

    [Fact]
    public async Task WithTheSwitchOff_TheVisitRoutes_RefuseACallerWithNothing_BeforeTheirHandler()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await using var server = await ServerAsync(w, PublicWallsSwitch.Off, VisitorContentWorld.Nobody());
        var visit = Uri.EscapeDataString(w.NewVisit());

        using var comments = await server.Client.GetAsync($"/api/walls/{w.Harness.WallId}/visits/{visit}/boulders/{w.BoulderId}/comments");
        using var videos = await server.Client.GetAsync($"/api/walls/{w.Harness.WallId}/visits/{visit}/boulders/{w.BoulderId}/videos");

        Assert.Equal(HttpStatusCode.Unauthorized, comments.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, videos.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/thumbnail")]
    public async Task AVisitorsClipRequests_AreCounted_PerAddress(string file)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var clip = await w.VideoAsync(w.Sharing);
        await using var server = await ServerAsync(w, PublicWallsSwitch.On, VisitorContentWorld.Nobody());

        var statuses = await ReadAsync(server, $"/api/beta-videos/{clip}{file}", who: null);

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests], statuses);
    }

    /// <summary>The link of a public wall opens no clip, so whoever sends it is a visitor like any other.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("/thumbnail")]
    public async Task AShareLinkOfAPublicWall_OpensNoClip_AndItsRequestsAreCounted(string file)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var clip = await w.VideoAsync(w.Hidden);
        await using (var db = w.Harness.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(x => x.Id == w.Harness.WallId).ExecuteUpdateAsync(u => u.SetProperty(x => x.ShareToken, "clip-share-token"));
        }

        await using var server = await ServerAsync(w, PublicWallsSwitch.On, VisitorContentWorld.Nobody());

        var statuses = await ReadAsync(server, $"/api/beta-videos/{clip}{file}?token=clip-share-token", who: null);

        Assert.Equal([HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests], statuses);
    }

    [Fact]
    public async Task AMembersClipRequests_AreNotCounted()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var clip = await w.VideoAsync(w.Hidden);
        var member = Substitute.For<ICurrentUserService>();
        member.GetCurrentUserAsync().Returns(w.Harness.Owner);
        await using var server = await ServerAsync(w, PublicWallsSwitch.On, member);

        var statuses = await ReadAsync(server, $"/api/beta-videos/{clip}", w.Harness.Owner.Id.ToString());

        Assert.All(statuses, s => Assert.Equal(HttpStatusCode.OK, s));
    }

    [Theory]
    [InlineData("")]
    [InlineData("/thumbnail")]
    public async Task ACallerWithNothing_AskingForClipsThatDoNotExist_IsCounted_BeforeAnythingIsRead(string file)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await using var server = await ServerAsync(w, PublicWallsSwitch.On, VisitorContentWorld.Nobody());

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < Burst + 2; i++)
        {
            using var response = await server.Client.GetAsync($"/api/beta-videos/{Guid.NewGuid()}{file}");
            statuses.Add(response.StatusCode);
        }

        Assert.Equal(
            [HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests],
            statuses);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/thumbnail")]
    public async Task WithTheSwitchOff_ACallerWithNothing_Gets401_WithoutAQuery_AndIsNotCounted(string file)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var clip = await w.VideoAsync(w.Sharing);

        // The visitor check's contexts throw when opened and its budget refuses: with the switch off it must answer
        // without opening one and without counting.
        var refusing = Substitute.For<IVisitorReadBudget>();
        var closed = new PublicVideoAccess(
            new ThrowingRootDbContextFactory(), new PublicOnlyDbContextFactory(w.Harness.RootContextFactory, PublicWallsSwitch.Off), refusing);
        var videos = new BetaVideoService(
            w.Harness.DbContextFactory, VisitorContentWorld.Nobody(), w.Harness.ActivityLog, w.Harness.BetaStorage,
            NullLogger<BetaVideoService>.Instance, publicAccess: closed);
        await using var server = await PublicReadPipeline.StartAsync(
            PublicWallsSwitch.Off,
            services =>
            {
                w.AddServices(services, PublicWallsSwitch.Off, VisitorContentWorld.Nobody());
                services.AddSingleton<IBetaVideoService>(videos);
                services.AddSingleton(new AnonymousReadRateLimiter(Burst, 1, TimeSpan.FromHours(1)));
            },
            app => app.MapBetaVideoFiles());

        var statuses = await ReadAsync(server, $"/api/beta-videos/{clip}{file}", who: null);

        Assert.False(await closed.MayWatchAsync(clip));
        Assert.All(statuses, s => Assert.Equal(HttpStatusCode.Unauthorized, s));
        refusing.DidNotReceive().TryTake();
    }

    [Theory]
    [InlineData("")]
    [InlineData("/thumbnail")]
    public async Task AShareTokenThatOpensNothing_TakesTheVisitorsPath_AndIsCountedLikeIt(string file)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var clip = await w.VideoAsync(w.Sharing);
        await using var server = await ServerAsync(w, PublicWallsSwitch.On, VisitorContentWorld.Nobody());

        var statuses = await ReadAsync(server, $"/api/beta-videos/{clip}{file}?token=made-up", who: null);

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests], statuses);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AKioskOrVisitLinkSession_IsNotCounted_OnItsOwnWallsClips(bool kiosk)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var clip = await w.VideoAsync(w.Sharing);
        await using var server = await SessionServerAsync(w, kiosk, w.Harness.WallId);

        var statuses = await ReadAsync(server, $"/api/beta-videos/{clip}", who: null);

        Assert.DoesNotContain(HttpStatusCode.TooManyRequests, statuses);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AKioskOrVisitLinkSessionOfAnotherWall_IsCounted_OnAPublicWallsClips(bool kiosk)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var clip = await w.VideoAsync(w.Sharing);
        await using var server = await SessionServerAsync(w, kiosk, Guid.NewGuid());

        var statuses = await ReadAsync(server, $"/api/beta-videos/{clip}", who: null);

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests], statuses);
    }

    // A kiosk tablet or a visit-link cookie bound to wall <paramref name="own"/>.
    private static Task<PublicReadPipeline> SessionServerAsync(VisitorContentWorld w, bool kiosk, Guid own) =>
        PublicReadPipeline.StartAsync(
            PublicWallsSwitch.On,
            services =>
            {
                w.AddServices(services, PublicWallsSwitch.On, VisitorContentWorld.Nobody());
                var session = Substitute.For<IKioskContext>();
                session.IsKiosk.Returns(kiosk);
                session.KioskWallId.Returns(kiosk ? own : null);
                session.VisitorWallId.Returns(kiosk ? null : own);
                session.VisitorExpiresAt.Returns(kiosk ? null : DateTimeOffset.UtcNow.AddHours(1));
                services.AddSingleton(session);
                services.AddSingleton(new AnonymousReadRateLimiter(Burst, 1, TimeSpan.FromHours(1)));
            },
            app => app.MapBetaVideoFiles());

    private static async Task<List<HttpStatusCode>> ReadAsync(PublicReadPipeline server, string path, string? who)
    {
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < Burst + 2; i++)
        {
            using var response = who is null ? await server.Client.GetAsync(path) : await server.Client.SendAsync(PublicReadPipeline.As(who, path));
            statuses.Add(response.StatusCode);
        }

        return statuses;
    }

    // The visit and clip routes over the world, with a read bucket of two that does not refill during the test.
    private static Task<PublicReadPipeline> ServerAsync(
        VisitorContentWorld w, PublicWallsSwitch publicWalls, ICurrentUserService currentUser, int burst = Burst) =>
        PublicReadPipeline.StartAsync(
            publicWalls,
            services =>
            {
                w.AddServices(services, publicWalls, currentUser);
                services.AddSingleton(new AnonymousReadRateLimiter(burst, 1, TimeSpan.FromHours(1)));
            },
            app =>
            {
                app.MapVisitorContent();
                app.MapBetaVideoFiles();
            });
}
