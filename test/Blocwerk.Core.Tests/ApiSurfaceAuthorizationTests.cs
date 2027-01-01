using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Blocwerk.Web;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.Endpoints;
using Blocwerk.Web.Endpoints.Feed;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <see cref="ApiKeySurface"/>'s prefixes are open by default: ANY endpoint mounted under
/// /api/walls or /api/v1 authenticates an API key, and only the endpoint's own authorization
/// metadata narrows that down to the wall the key was issued for. An endpoint added there without
/// it is a cross-wall read waiting to happen — this test fails the build instead.
/// </summary>
/// <remarks>
/// The real host cannot be started here: it migrates Postgres on startup, so a WebApplicationFactory
/// would need a live database. The route table is therefore rebuilt from the very registration
/// calls Program.Main makes for these prefixes — <c>MapControllers</c>, <c>MapWallPhotos</c> and
/// <c>MapWallGalleryImages</c>. Anything mapped under a covered prefix must be registered through
/// one of those, which is why the wall photo routes were moved out of Program.cs into
/// <see cref="WallPhotoEndpoints"/>.
/// </remarks>
public class ApiSurfaceAuthorizationTests
{
    /// <summary>The sync routes a visitor of a public wall reads too (<see cref="BlocwerkPolicies.PublicRead"/>).</summary>
    private static readonly HashSet<string> PublicReadRoutes =
    [
        AssetEndpoints.Route, AssetEndpoints.VariantRoute, DocumentEndpoints.Route, DocumentEndpoints.IndexRoute,
        FeedEndpoints.WallChangesRoute, FeedEndpoints.StreamRoute, ShareWallReadEndpoints.View3DRoute, ShareWallReadEndpoints.LeaderboardRoute,
        VisitorAvatarEndpoints.Route, VisitorContentEndpoints.CommentsRoute, VisitorContentEndpoints.VideosRoute,
        PublicVisitEndpoint.Route, ScanViewEndpoint.Route, VisitorWallEndpoint.Route, VisitorWallEndpoint.BoulderRoute,
    ];

    /// <summary>The offline client's wall routes a linked device key may read (<see cref="BlocwerkPolicies.WallSync"/>).</summary>
    private const string MeWallsRoute = "api/v1/me/walls";

    private static readonly string[] SyncRoutes =
    [
        DocumentEndpoints.IndexRoute,
        DocumentEndpoints.Route,
        AssetEndpoints.Route,
        AssetEndpoints.VariantRoute,
        ScanViewEndpoint.Route,
        ManifestEndpoints.ManifestRoute,
        FeedEndpoints.WallChangesRoute,
        FeedEndpoints.StreamRoute,
        ShareWallReadEndpoints.View3DRoute,
        ShareWallReadEndpoints.LeaderboardRoute,
    ];

    [Fact]
    public void EveryEndpointUnderAnApiKeyPrefix_DeclaresItsOwnAuthorization()
    {
        var unguarded = CoveredEndpoints()
            .Where(e => e.Metadata.GetMetadata<IAuthorizeData>() is null
                        && e.Metadata.GetMetadata<DeniesApiKeyPrincipals>() is null)
            .Select(e => $"{e.RoutePattern.RawText} ({e.DisplayName})")
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

        var message = "These endpoints sit under an ApiKeySurface prefix but declare no "
            + "authorization, so a leaked API key authenticates them as the key's owner with full "
            + "membership visibility. Add [Authorize(...)]/RequireAuthorization, or reject "
            + "API-key principals the way WallPhotoEndpoints does with DenyApiKeyPrincipals():"
            + Environment.NewLine
            + string.Join(Environment.NewLine, unguarded);

        Assert.True(unguarded.Count == 0, message);
    }

    /// <summary>
    /// <see cref="ApiKeySurface.HasExplicitAuthorization"/> only proves an endpoint declares SOME
    /// authorization — it cannot prove the endpoint compares the route's wallId against the wall
    /// the key was issued for. That comparison lives in <c>WallScopedApiController.GuardWall</c>,
    /// so every controller action under /api/walls has to inherit it. A plain
    /// <c>ControllerBase</c> action with <c>[Authorize(Policy = WallApiKey)]</c> would satisfy the
    /// runtime check and the metadata test above while reading any wall it likes — this test is
    /// what stops it.
    /// </summary>
    [Fact]
    public void EveryWallScopedControllerAction_DerivesFromWallScopedApiController()
    {
        var offenders = CoveredEndpoints()
            .Where(e => ToPath(e.RoutePattern.RawText)
                .StartsWithSegments(ApiKeySurface.WallApiPrefix, StringComparison.OrdinalIgnoreCase))
            .Where(e => e.Metadata.GetMetadata<DeniesApiKeyPrincipals>() is null)
            .Select(e => new
            {
                Route = e.RoutePattern.RawText,
                Action = e.Metadata.GetMetadata<ControllerActionDescriptor>(),
            })
            .Where(x => x.Action is null
                        || !typeof(WallScopedApiController).IsAssignableFrom(x.Action.ControllerTypeInfo.AsType()))
            .Select(x => $"{x.Route} ({x.Action?.ControllerTypeInfo.FullName ?? "not a controller action"})")
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

        var message = "These endpoints sit under " + ApiKeySurface.WallApiPrefix + " but are not "
            + "declared on a controller deriving from WallScopedApiController, so nothing forces "
            + "them to call GuardWall(wallId) — a key issued for one wall could act on another. "
            + "Derive the controller from WallScopedApiController and guard the route's wallId, or "
            + "reject API-key principals the way WallPhotoEndpoints does with DenyApiKeyPrincipals():"
            + Environment.NewLine
            + string.Join(Environment.NewLine, offenders);

        Assert.True(offenders.Count == 0, message);
    }

    [Fact]
    public void TheRouteTableActuallyContainsTheCoveredEndpoints()
    {
        // Without this the test above passes vacuously the day a registration call is renamed.
        var routes = CoveredEndpoints()
            .Select(e => ToPath(e.RoutePattern.RawText).Value ?? string.Empty)
            .ToList();

        Assert.Contains("/api/walls/{wallId:guid}/photo", routes);
        Assert.Contains("/api/walls/{wallId:guid}/temperature", routes);
        Assert.Contains("/api/walls/{wallId:guid}/panels/{panelId:guid}/photo", routes);
        Assert.Contains("/api/walls/{wallId:guid}/panels/{panelId:guid}/staged-photo", routes);
        Assert.Contains("/api/walls/{wallId:guid}/panels/{panelId:guid}/closeup", routes);
        Assert.Contains("/api/walls/{wallId:guid}/geometry/{modelId:guid}/textures/{facetId}", routes);
        Assert.Contains("/api/walls/{wallId:guid}/geometry/{modelId:guid}/splat", routes);
        Assert.Contains("/api/walls/{wallId:guid}/a/{sha}", routes);
        Assert.Contains("/api/walls/{wallId:guid}/a/{sha}/{width:int}", routes);
        Assert.Contains("/api/walls/{wallId:guid}/manifest", routes);
        Assert.Contains("/api/walls/{wallId:guid}/d/{kind}/{sha}", routes);
        Assert.Contains(DocumentEndpoints.IndexRoute, routes);

        Assert.Contains(FeedEndpoints.WallChangesRoute, routes);
        Assert.Contains(FeedEndpoints.StreamRoute, routes);
        Assert.Contains(FeedEndpoints.DeviceSelfChangesRoute, routes);
        Assert.Contains(MineEndpoints.DeviceRoute, routes);
        Assert.Contains("/api/v1/me/sessions", routes);
        Assert.Contains("/api/captures/{captureId:guid}/video", routes);
        Assert.Contains("/api/refreshes/{refreshId:guid}/files", routes);
        Assert.Contains("/api/refreshes/{refreshId:guid}/checks/{checkId:guid}/{view}", routes);

        // The browser gallery route lives under /media, outside the prefixes, so it must NOT show
        // up here — if it ever moved under /api/walls this assertion would say so. The companion app's gallery
        // writes are device-key routes, pinned by DeviceApiRoutePostureTests.
        Assert.DoesNotContain(routes, r => r.Contains("/gallery/", StringComparison.Ordinal) && !IsDeviceOnly(r));
    }

    /// <summary>
    /// HTTP routes are kept out of the Blazor page route space, and the gallery byte route was the
    /// one offender: it used to sit at /walls/{wallId}/gallery/… next to the @page "/walls" pages.
    /// The DoesNotContain assertion above would keep passing if the route simply vanished, so this
    /// pins where it actually is — under /media, which is neither a Blazor page prefix nor an
    /// <see cref="ApiKeySurface"/> prefix.
    /// </summary>
    [Fact]
    public void TheGalleryRoute_LivesUnderMedia_AndOutsideTheBlazorAndApiKeyPrefixes()
    {
        var gallery = AllEndpoints()
            .Select(e => ToPath(e.RoutePattern.RawText))
            .Where(p => (p.Value ?? string.Empty).Contains("/gallery/", StringComparison.Ordinal) && !IsDeviceOnly(p.Value))
            .ToList();

        var route = Assert.Single(gallery);

        Assert.Equal("/media/walls/{wallId:guid}/gallery/{source}/{id:guid}", route.Value);
        Assert.True(route.StartsWithSegments("/media", StringComparison.Ordinal));
        Assert.False(route.StartsWithSegments("/walls", StringComparison.OrdinalIgnoreCase));
        Assert.False(ApiKeySurface.Covers(route));
    }

    /// <summary>
    /// <see cref="DeniesApiKeyPrincipals"/> alone satisfies the guard test above, and the panel
    /// photo routes carried nothing but that: no <c>[Authorize]</c>, no <c>RequireAuthorization</c>,
    /// and the app declares no fallback policy — so two guessed guids read a panel photo of any
    /// wall from the open internet. Rejecting machine callers is not the same as admitting only
    /// people who may see the wall.
    /// </summary>
    [Fact]
    public void TheWallMediaByteRoutes_RequireAuthorization_NotOnlyAnApiKeyRejection()
    {
        var mediaRoutes = AllEndpoints()
            .Where(e => (e.RoutePattern.RawText ?? string.Empty)
                .Contains("/panels/", StringComparison.Ordinal)
                || (e.RoutePattern.RawText ?? string.Empty)
                    .Contains("/gallery/", StringComparison.Ordinal)
                || (e.RoutePattern.RawText ?? string.Empty)
                    .Contains("/a/{sha}", StringComparison.Ordinal)
                || (e.RoutePattern.RawText ?? string.Empty)
                    .Contains("/d/{kind}/{sha}", StringComparison.Ordinal)
                || (e.RoutePattern.RawText ?? string.Empty)
                    .EndsWith("/manifest", StringComparison.Ordinal)
                || e.RoutePattern.RawText == ScanViewEndpoint.Route
                || (e.RoutePattern.RawText ?? string.Empty)
                    .EndsWith("/docs", StringComparison.Ordinal))
            .Where(e => !IsDeviceOnly(e.RoutePattern.RawText))
            .ToList();

        Assert.NotEmpty(mediaRoutes);

        foreach (var route in mediaRoutes)
        {
            var authorize = route.Metadata.GetMetadata<IAuthorizeData>();
            Assert.True(
                authorize is not null,
                $"{route.RoutePattern.RawText} serves wall bytes but declares no authorization.");

            // The gallery policy is the one that admits a signed-in caller OR an anonymous viewer
            // holding a share token, while rejecting an API-key principal — anything else here
            // either locks out share links or lets a leaked key walk other walls. The offline
            // client's sync routes take its one widening: a linked device key, read as its owner.
            // The routes a visitor of a public wall reads take the sync policy's second widening: a caller with nothing,
            // only while the instance runs public walls (PublicReadPolicyTests).
            var expected = PublicReadRoutes.Contains(route.RoutePattern.RawText)
                ? BlocwerkPolicies.PublicRead
                : SyncRoutes.Contains(route.RoutePattern.RawText) ? BlocwerkPolicies.WallSync : BlocwerkPolicies.WallGalleryImage;
            Assert.Equal(expected, authorize!.Policy);
        }
    }

    /// <summary>
    /// The feed's wall routes (catch-up and stream) serve every kind of a wall's changes, so they take the wall media's
    /// posture: the gallery-image policy (a person, a share token or the wall's kiosk) AND an API-key rejection, never a
    /// key's owner's membership. <c>/api/me/changes</c> lies outside the API-key surface, so a key authenticates nobody
    /// there, and it requires a signed-in human. All three are rate limited.
    /// </summary>
    [Fact]
    public void TheFeedRoutes_AreGuarded_AndRateLimited()
    {
        var endpoints = AllEndpoints();
        foreach (var route in new[] { FeedEndpoints.WallChangesRoute, FeedEndpoints.StreamRoute })
        {
            var endpoint = Assert.Single(endpoints.Where(e => e.RoutePattern.RawText == route));
            Assert.True(ApiKeySurface.Covers(ToPath(route)));
            Assert.Equal(BlocwerkPolicies.PublicRead, endpoint.Metadata.GetMetadata<IAuthorizeData>()?.Policy);
            Assert.True(endpoint.Metadata.GetMetadata<DeniesApiKeyPrincipals>()?.ExceptDeviceKeys);
            Assert.Equal(FeedEndpoints.RateLimitPolicy, endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName);
        }

        var device = Assert.Single(endpoints.Where(e => e.RoutePattern.RawText == FeedEndpoints.DeviceSelfChangesRoute));
        Assert.True(ApiKeySurface.Covers(ToPath(FeedEndpoints.DeviceSelfChangesRoute)));
        Assert.Equal(BlocwerkPolicies.DeviceApiKey, device.Metadata.GetMetadata<IAuthorizeData>()?.Policy);
        Assert.True(device.Metadata.GetMetadata<DeniesApiKeyPrincipals>()?.ExceptDeviceKeys);
        Assert.Equal(FeedEndpoints.RateLimitPolicy, device.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName);

        var self = Assert.Single(endpoints.Where(e => e.RoutePattern.RawText == FeedEndpoints.SelfChangesRoute));
        Assert.False(ApiKeySurface.Covers(ToPath(FeedEndpoints.SelfChangesRoute)));
        Assert.NotNull(self.Metadata.GetMetadata<IAuthorizeData>());
        Assert.Null(self.Metadata.GetMetadata<IAuthorizeData>()!.Policy); // the default policy: a signed-in human
        Assert.Equal(FeedEndpoints.RateLimitPolicy, self.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName);

        // The stream holds its request open on purpose; the slow-request log must leave it out.
        Assert.NotNull(Assert.Single(endpoints.Where(e => e.RoutePattern.RawText == FeedEndpoints.StreamRoute))
            .Metadata.GetMetadata<Blocwerk.Web.LongPollEndpoint>());
    }

    /// <summary>
    /// The data documents' index (Phase 3, PR 3.1) lists every document of a wall for the caller's class, so it takes the
    /// documents' own posture: under the API-key surface, the gallery-image policy, and the API-key rejection.
    /// </summary>
    [Fact]
    public void TheDataDocumentIndex_IsGuardedLikeTheDocuments()
    {
        var endpoints = AllEndpoints();
        foreach (var route in new[] { DocumentEndpoints.IndexRoute, DocumentEndpoints.Route })
        {
            var endpoint = Assert.Single(endpoints.Where(e => e.RoutePattern.RawText == route));
            Assert.True(ApiKeySurface.Covers(ToPath(route)));
            Assert.Equal(BlocwerkPolicies.PublicRead, endpoint.Metadata.GetMetadata<IAuthorizeData>()?.Policy);
            Assert.True(endpoint.Metadata.GetMetadata<DeniesApiKeyPrincipals>()?.ExceptDeviceKeys);
        }
    }

    /// <summary>
    /// The reader's own marks (Phase 3, PR 3.4) are one person's data: outside the API-key prefixes, so a bearer there
    /// authenticates nobody, the default policy (a signed-in human), and the API-key rejection on top.
    /// </summary>
    [Fact]
    public void TheMineRoute_IsForASignedInHumanOnly()
    {
        var mine = Assert.Single(AllEndpoints().Where(e => e.RoutePattern.RawText == MineEndpoints.Route));

        Assert.False(ApiKeySurface.Covers(ToPath(MineEndpoints.Route)));
        Assert.NotNull(mine.Metadata.GetMetadata<IAuthorizeData>());
        Assert.Null(mine.Metadata.GetMetadata<IAuthorizeData>()!.Policy);
        Assert.Null(mine.Metadata.GetMetadata<IAllowAnonymous>());
        Assert.False(mine.Metadata.GetMetadata<DeniesApiKeyPrincipals>()?.ExceptDeviceKeys);

        var device = Assert.Single(AllEndpoints().Where(e => e.RoutePattern.RawText == MineEndpoints.DeviceRoute));
        Assert.True(ApiKeySurface.Covers(ToPath(MineEndpoints.DeviceRoute)));
        Assert.Equal(BlocwerkPolicies.DeviceApiKey, device.Metadata.GetMetadata<IAuthorizeData>()?.Policy);
        Assert.True(device.Metadata.GetMetadata<DeniesApiKeyPrincipals>()?.ExceptDeviceKeys);
        Assert.Equal(FeedEndpoints.RateLimitPolicy, device.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName);
    }

    /// <summary>
    /// A linked device key gets through on exactly the offline client's sync routes, their <c>/api/v1/me</c> aliases and
    /// the companion app's own routes (<see cref="DeviceApiRoutePostureTests.DeviceOnlyRoutes"/>). Widening any other
    /// route to it is a decision these lists have to show.
    /// </summary>
    [Fact]
    public void OnlyTheSyncRoutes_AdmitADeviceKey()
    {
        var admitting = AllEndpoints()
            .Where(e => e.Metadata.GetMetadata<DeniesApiKeyPrincipals>()?.ExceptDeviceKeys == true
                        || e.Metadata.GetMetadata<IAuthorizeData>()?.Policy is BlocwerkPolicies.WallSync or BlocwerkPolicies.DeviceApiKey or BlocwerkPolicies.LoggingApiKey

                        // PublicRead admits a device key as a policy; a route whose filter refuses every key (the visit's
                        // avatars) still admits none.
                        || (e.Metadata.GetMetadata<IAuthorizeData>()?.Policy is BlocwerkPolicies.PublicRead
                            && e.Metadata.GetMetadata<DeniesApiKeyPrincipals>() is not { ExceptDeviceKeys: false }))
            .Select(e => e.RoutePattern.RawText!)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(
            SyncRoutes
                .Concat([FeedEndpoints.DeviceSelfChangesRoute, MineEndpoints.DeviceRoute, MeWallsRoute])

                // Reading a shape: the app's key, or whoever may see the wall without one; no personal or wall key.
                .Concat([HoldModelEndpoints.Route])
                .Concat(DeviceApiRoutePostureTests.DeviceOnlyRoutes.Select(r => r.Route))
                .Concat(DeviceApiRoutePostureTests.LoggingRoutes.Select(r => r.Route))
                .Order(StringComparer.Ordinal),
            admitting);
    }

    /// <summary>The companion app's wall list: a device key only, on the API-key surface, rate limited like the feed.</summary>
    [Fact]
    public void TheDeviceWallList_IsForADeviceKeyOnly_AndRateLimited()
    {
        var walls = Assert.Single(AllEndpoints().Where(e => e.RoutePattern.RawText == MeWallsRoute));

        Assert.True(ApiKeySurface.Covers(ToPath(MeWallsRoute)));
        Assert.Equal(BlocwerkPolicies.DeviceApiKey, walls.Metadata.GetMetadata<IAuthorizeData>()?.Policy);
        Assert.Equal(FeedEndpoints.RateLimitPolicy, walls.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName);
    }

    /// <summary>
    /// The deploy hook's announce and pre-deploy flush routes have to live under an <see cref="ApiKeySurface"/> prefix,
    /// or the bearer would be forwarded to the cookie scheme and arrive anonymous — and they must be
    /// gated by the installation policy specifically, not by "any key".
    /// </summary>
    [Theory]
    [InlineData("api/v1/maintenance/announce")]
    [InlineData("api/v1/maintenance/flush-edits")]
    [InlineData("api/v1/maintenance/update-soon")]
    public void TheMaintenanceRoutes_AreCovered_AndInstallationScoped(string route)
    {
        var announce = Assert.Single(AllEndpoints().Where(e => e.RoutePattern.RawText == route));

        Assert.True(ApiKeySurface.Covers(ToPath(announce.RoutePattern.RawText)));

        var authorize = announce.Metadata.GetMetadata<IAuthorizeData>();
        Assert.NotNull(authorize);
        Assert.Equal(BlocwerkPolicies.InstallationApiKey, authorize!.Policy);
    }

    /// <summary>
    /// The beacon a disconnected browser polls. It must answer identically to everyone — no
    /// authorization metadata to challenge, and outside the API-key prefixes so a bearer presented
    /// there resolves nobody.
    /// </summary>
    [Fact]
    public void TheAliveBeacon_IsAnonymous_AndOutsideTheApiKeySurface()
    {
        var alive = Assert.Single(AllEndpoints().Where(e => e.RoutePattern.RawText == "/alive"));

        Assert.Null(alive.Metadata.GetMetadata<IAuthorizeData>());
        Assert.NotNull(alive.Metadata.GetMetadata<IAllowAnonymous>());
        Assert.False(ApiKeySurface.Covers(ToPath(alive.RoutePattern.RawText)));
    }

    /// <summary>
    /// The OpenAPI document describes routes, it changes nothing: open to anyone (the repository is public), a GET only,
    /// and outside the API-key prefixes, so a key authenticates nobody there.
    /// </summary>
    [Fact]
    public void TheOpenApiDocument_IsAnonymous_ReadOnly_AndOutsideTheApiKeySurface()
    {
        var document = Assert.Single(AllEndpoints().Where(e => e.RoutePattern.RawText == OpenApiDescription.Route));

        Assert.NotNull(document.Metadata.GetMetadata<IAllowAnonymous>());
        Assert.Equal(["GET"], document.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods);
        Assert.False(ApiKeySurface.Covers(ToPath(document.RoutePattern.RawText)));
    }

    /// <summary>
    /// The route table, built once: every build is a <see cref="WebApplication"/> whose configuration watches its files,
    /// and one per call (every row of the route posture theories) used up the CI runner's inotify instances, failing
    /// unrelated host-based tests later in the run.
    /// </summary>
    private static readonly Lazy<IReadOnlyList<RouteEndpoint>> RouteTable = new(() =>
    {
        IEndpointRouteBuilder routes = BuildRouteTable();

        return routes.DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .ToList();
    });

    /// <summary>Every endpoint the registration calls under test produce.</summary>
    internal static IReadOnlyList<RouteEndpoint> AllEndpoints() => RouteTable.Value;

    /// <summary>Every registered endpoint whose route falls under an API-key prefix.</summary>
    private static IReadOnlyList<RouteEndpoint> CoveredEndpoints()
    {
        return AllEndpoints()
            .Where(endpoint => ApiKeySurface.Covers(ToPath(endpoint.RoutePattern.RawText)))
            .ToList();
    }

    private static WebApplication BuildRouteTable()
    {
        var builder = WebApplication.CreateBuilder();

        // Only what MapControllers needs to materialise its action endpoints. Nothing is
        // constructed: controller instances and their services are resolved per request.
        builder.Services
            .AddControllers()
            .AddApplicationPart(typeof(WallTemperatureController).Assembly);
        builder.Services.AddAuthorization();
        builder.Services.AddBlocwerkOpenApi();

        // Minimal APIs infer "service vs body" from what the container knows about, so the
        // services their handlers take have to be registered for the routes to materialise. They
        // are never resolved here — no request is executed — so substitutes are enough.
        builder.Services.AddSingleton(Substitute.For<IWallService>());
        builder.Services.AddSingleton(Substitute.For<IWallImageService>());
        builder.Services.AddSingleton(Substitute.For<IWallImageStorage>());
        builder.Services.AddSingleton(Substitute.For<ICurrentUserService>());
        builder.Services.AddSingleton(Substitute.For<IWallPanelService>());
        builder.Services.AddSingleton(Substitute.For<IMaintenanceAnnouncer>());
        builder.Services.AddSingleton(new Blocwerk.Web.State.EditFlushHub(Microsoft.Extensions.Logging.Abstractions.NullLogger<Blocwerk.Web.State.EditFlushHub>.Instance));
        builder.Services.AddSingleton(Substitute.For<IKioskContext>());
        builder.Services.AddSingleton(Substitute.For<IDbContextFactory<BlocwerkDbContext>>());
        builder.Services.AddSingleton(Substitute.For<Blocwerk.Core.Capture.ICaptureFileStore>());
        builder.Services.AddSingleton(Substitute.For<Blocwerk.Core.Capture.IWallCaptureService>());
        builder.Services.AddSingleton(new Blocwerk.Core.Capture.WallCapturePipelineOptions());
        builder.Services.AddSingleton(Substitute.For<Blocwerk.Core.Refresh.IWallRefreshService>());
        builder.Services.AddSingleton(new Blocwerk.Core.Services.HybridZoom.HybridZoomOptions());
        builder.Services.AddSingleton(Substitute.For<Blocwerk.Core.Services.HybridZoom.IHybridZoomService>());
        builder.Services.AddSingleton(Substitute.For<Blocwerk.Core.Assets.Resolution.IAssetResolver>());
        builder.Services.AddSingleton(Substitute.For<Blocwerk.Core.Services.ScanView.IScanViewService>());
        builder.Services.AddSingleton(Substitute.For<IImageVariantCache>());
        builder.Services.AddSingleton(Substitute.For<Blocwerk.Core.Services.HoldProducts.IWallHoldProductService>());

        var app = builder.Build();
        app.MapControllers();
        app.MapWallPhotos();
        app.MapWallGalleryImages();

        // The panel photo routes were missing here, which is precisely how they came to sit under
        // /api/walls with no authorization at all: the guard test below could not see them.
        app.MapWallPanelPhotos();

        // The hybrid zoom's panel close-ups sit under /api/walls too.
        app.MapWallPanelCloseUp();

        // Glyph model textures (3D view) sit under /api/walls as well.
        app.MapWallGeometryTextures();
        app.MapWallGeometrySplats();

        // The content-addressed asset routes (hashed) sit under /api/walls as well.
        app.MapAssets();

        // The scan imagery behind the photo viewer sits under /api/walls as well.
        app.MapScanView();

        // The working-data documents beside them (/d/{kind}/{sha}) and the data documents' index (/docs).
        app.MapWallDocuments();

        // The demo wall's 3D view and leaderboard for a share link.
        app.MapShareWallReads();

        // A visitor's avatars of a public wall, by the visit's opaque handle.
        app.MapVisitorAvatars();
        app.MapVisitorContent();
        app.MapPublicVisit();
        app.MapVisitorWall();

        // Their manifest sits under /api/walls too; the partition route under /api/me, outside the prefixes.
        app.MapAssetManifest();

        // The live feed's catch-up and stream routes sit under /api/walls too (and /api/me/changes beside them).
        app.MapFeed();

        // The reader's own marks sit under /api/me, outside the prefixes (PR 3.4).
        app.MapMine();
        app.MapHoldModels();

        // The capture video upload sits under /api/captures, an API-key prefix for personal keys.
        app.MapCaptureVideoUpload();

        // The wall update's file drop sits under /api/refreshes, an API-key prefix for personal write keys.
        app.MapWallRefreshUpload();
        app.MapWallRefreshCheckCrops();

        // The liveness beacon: mapped here so the anonymity assertion below sees the real route
        // rather than a copy of it.
        app.MapAlive();

        // The app admin's demo routes sit under /api/admin, outside the prefixes (DemoAdminEndpointTests reads them here).
        app.MapDemoAdmin();

        // The list of public walls, as an instance that runs them maps it.
        app.MapPublicWallList(Blocwerk.Core.Access.PublicWallsSwitch.On);

        // Request Access for a signed-in browser user (the device key's routes are the controller's).
        app.MapWallAccessRequests();

        // The OpenAPI document: anonymous, outside the API-key prefixes.
        app.MapBlocwerkOpenApi();
        Blocwerk.Web.AppApi.AppApiEndpoints.MapAppApiInfo(app);
        return app;
    }

    private static PathString ToPath(string? rawText)
    {
        if (string.IsNullOrEmpty(rawText))
        {
            return PathString.Empty;
        }

        return new PathString(rawText.StartsWith('/') ? rawText : "/" + rawText);
    }

    // A companion-app route, pinned (device key only, no-store, rate limited) by DeviceApiRoutePostureTests.
    private static bool IsDeviceOnly(string? route) =>
        DeviceApiRoutePostureTests.DeviceOnlyRoutes.Concat(DeviceApiRoutePostureTests.LoggingRoutes).Any(r => r.Route == (route ?? string.Empty).TrimStart('/'));
}
