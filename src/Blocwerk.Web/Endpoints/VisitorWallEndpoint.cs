// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.Json.Serialization;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Public;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// What the wall page and the boulder page show a visitor of a public wall about its people, for an app:
/// <c>GET /api/walls/{wallId}/visitor</c> (activity, members, leaderboard, whether there is a 3D view) and
/// <c>GET /api/walls/{wallId}/boulders/{boulderId}/visitor</c> (comments, activity). Read by the pages' own queries.
/// The made-up names belong to one answer, so it is never stored; there is no token to keep. A wall that is not public
/// now, and a boulder a visitor does not see, are the same 404 as ones that do not exist. Counted per address as a page
/// load is; no API key.
/// </summary>
public static class VisitorWallEndpoint
{
    /// <summary>The wall's route.</summary>
    public const string Route = "/api/walls/{wallId:guid}/visitor";

    /// <summary>The boulder's route.</summary>
    public const string BoulderRoute = "/api/walls/{wallId:guid}/boulders/{boulderId:guid}/visitor";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Maps the routes.</summary>
    /// <param name="app">The app.</param>
    public static void MapVisitorWall(this WebApplication app)
    {
        Map<VisitorWallResponse>(app, Route, WallAsync);
        Map<VisitorBoulderResponse>(app, BoulderRoute, BoulderAsync);
    }

    internal static async Task<IResult> WallAsync(Guid wallId, HttpContext http, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = AssetResponse.NoStoreCacheControl;
        var (reads, root, parts, viewer) = await SourcesAsync(http);
        return await PublicWallGlance.ReadAsync(reads, root, parts, wallId, viewer, ct) is { } wall
            ? Results.Json(VisitorWallResponse.Of(wall), Json)
            : Results.NotFound();
    }

    internal static async Task<IResult> BoulderAsync(Guid wallId, Guid boulderId, HttpContext http, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = AssetResponse.NoStoreCacheControl;
        var (reads, root, parts, viewer) = await SourcesAsync(http);
        return await PublicWallGlance.BoulderAsync(reads, root, parts, wallId, boulderId, viewer, ct) is { } boulder
            ? Results.Json(VisitorBoulderResponse.Of(boulder), Json)
            : Results.NotFound();
    }

    private static void Map<TResponse>(WebApplication app, string route, Delegate handler) =>
        app.MapGet(route, handler)
            .RequireAuthorization(BlocwerkPolicies.PublicRead)
            .DenyApiKeyPrincipals()
            .WithMetadata(new OpenApiAppRouteAttribute())
            .AddEndpointFilter(PublicVisitEndpoint.CountedAsync)
            .Produces<TResponse>()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status429TooManyRequests);

    private static async Task<(PublicOnlyDbContextFactory Reads, RootDbContextFactory Root, GuestNameParts Parts, Guid? Viewer)> SourcesAsync(HttpContext http)
    {
        var services = http.RequestServices;
        return (
            services.GetRequiredService<PublicOnlyDbContextFactory>(),
            services.GetRequiredService<RootDbContextFactory>(),
            services.GetRequiredService<GuestNameParts>(),
            await VisitorContentEndpoints.ViewerAsync(services.GetService<ICurrentUserService>()));
    }
}
