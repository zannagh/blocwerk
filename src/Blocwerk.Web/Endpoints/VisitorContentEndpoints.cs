// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.Json.Serialization;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Public;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// A boulder's comments and beta videos for one visit to a public wall:
/// <c>GET /api/walls/{wallId}/visits/{visit}/boulders/{boulderId}/comments</c> and <c>…/videos</c>. The answers are made
/// per visit (the names in them are the visit's), so they are never stored. The visit is the sealed token the server
/// issued for this wall (<see cref="IVisitKeys"/>). The wall must be public and the boulder
/// published and unarchived, both asked of a public-only context, and no report may be open about it; every refusal is the same 404. A field that is hidden
/// is not written at all.
/// </summary>
public static class VisitorContentEndpoints
{
    /// <summary>The comments route.</summary>
    public const string CommentsRoute = "/api/walls/{wallId:guid}/visits/{visit}/boulders/{boulderId:guid}/comments";

    /// <summary>The videos route.</summary>
    public const string VideosRoute = "/api/walls/{wallId:guid}/visits/{visit}/boulders/{boulderId:guid}/videos";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Maps the routes.</summary>
    /// <param name="app">The app.</param>
    public static void MapVisitorContent(this WebApplication app)
    {
        app.MapGet(CommentsRoute, CommentsAsync)
            .RequireAuthorization(BlocwerkPolicies.PublicRead)
            .DenyApiKeyPrincipals()
            .RequireAnonymousReadRateLimit()
            .WithMetadata(new OpenApiAppRouteAttribute())
            .Produces<IReadOnlyList<PublicComment>>()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status429TooManyRequests);
        app.MapGet(VideosRoute, VideosAsync)
            .RequireAuthorization(BlocwerkPolicies.PublicRead)
            .DenyApiKeyPrincipals()
            .RequireAnonymousReadRateLimit()
            .WithMetadata(new OpenApiAppRouteAttribute())
            .Produces<IReadOnlyList<PublicVideo>>()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status429TooManyRequests);
    }

    internal static async Task<IResult> CommentsAsync(Guid wallId, string visit, Guid boulderId, HttpContext http, CancellationToken ct)
    {
        if (await OpenAsync(http, wallId, visit, boulderId, ct) is not var (db, identities, viewerId))
        {
            return Results.NotFound();
        }

        await using (db)
        {
            return Results.Json(await PublicVisitContent.CommentsAsync(db, wallId, boulderId, identities, viewerId, ct), Json);
        }
    }

    internal static async Task<IResult> VideosAsync(Guid wallId, string visit, Guid boulderId, HttpContext http, CancellationToken ct)
    {
        if (await OpenAsync(http, wallId, visit, boulderId, ct) is not var (db, identities, viewerId))
        {
            return Results.NotFound();
        }

        await using (db)
        {
            return Results.Json(await PublicVisitContent.VideosAsync(db, boulderId, identities, viewerId, ct), Json);
        }
    }

    // The visit's key, the public wall and the visible boulder, then an ordinary context and the visit's identities.
    private static async Task<(BlocwerkDbContext Db, IReadOnlyDictionary<Guid, VisitorIdentity> Identities, Guid? ViewerId)?> OpenAsync(
        HttpContext http, Guid wallId, string visit, Guid boulderId, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = AssetResponse.NoStoreCacheControl;
        var services = http.RequestServices;
        if (services.GetRequiredService<IVisitKeys>().Open(visit, wallId) is not { } key)
        {
            return null;
        }

        await using (var publicDb = services.GetRequiredService<PublicOnlyDbContextFactory>().CreateDbContext())
        {
            if ((await PublicWalls.GrantAsync(publicDb, wallId, ct)).Kind != WallReadGrantKind.Public
                || !await publicDb.Boulders.AnyAsync(b => b.Id == boulderId && b.WallId == wallId, ct))
            {
                return null;
            }
        }

        var db = services.GetRequiredService<RootDbContextFactory>().CreateDbContext();
        if ((await GuestReports.BouldersAsync(db, wallId, ct)).Contains(boulderId))
        {
            await db.DisposeAsync();
            return null;
        }

        var identities = VisitorIdentities.Assign(key, await PublicPeople.OfWallAsync(db, wallId, ct));
        return (db, identities, await ViewerAsync(services.GetService<ICurrentUserService>()));
    }

    internal static async Task<Guid?> ViewerAsync(ICurrentUserService? currentUser)
    {
        if (currentUser is null)
        {
            return null;
        }

        try
        {
            return (await currentUser.GetCurrentUserAsync()).Id;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}
