// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Public;
using Blocwerk.Web.Access;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// <c>GET /api/walls/{wallId}/boulders/{boulderId}/visit</c>: a new visit to a public wall, for an app that reads the wall
/// with no account (the web's static boulder page makes its own on every load). The token opens the visit's comments,
/// clips and avatars of that wall (<c>/api/walls/{w}/visits/{visit}/…</c>) until it expires. Only a published,
/// unarchived boulder with no open report, of a wall that is public now, with the instance switch on: anything else is the same 404, as for a
/// wall that does not exist. Counted per address in the static pages' bucket (<see cref="PublicPageBucket"/>), as a
/// page load is; never cached; no API key.
/// </summary>
public static class PublicVisitEndpoint
{
    /// <summary>The route.</summary>
    public const string Route = "/api/walls/{wallId:guid}/boulders/{boulderId:guid}/visit";

    /// <summary>Maps the route.</summary>
    /// <param name="app">The app.</param>
    public static void MapPublicVisit(this WebApplication app)
    {
        app.MapGet(Route, HandleAsync)
            .RequireAuthorization(BlocwerkPolicies.PublicRead)
            .DenyApiKeyPrincipals()
            .WithMetadata(new OpenApiAppRouteAttribute())
            .AddEndpointFilter(CountedAsync)
            .Produces<PublicVisitResponse>()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status429TooManyRequests);
    }

    // Counted per address in the static pages' bucket: a visit is what a boulder page load is to the app.
    internal static async ValueTask<object?> CountedAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (http.RequestServices.GetRequiredService<PublicPageBucket>().TryAcquire(http.Connection.RemoteIpAddress))
        {
            return await next(context);
        }

        http.Response.Headers.CacheControl = AssetResponse.NoStoreCacheControl;
        http.Response.Headers.RetryAfter = PublicPageBucket.RetryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Results.StatusCode(StatusCodes.Status429TooManyRequests);
    }

    internal static async Task<IResult> HandleAsync(Guid wallId, Guid boulderId, HttpContext http, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = AssetResponse.NoStoreCacheControl;
        var services = http.RequestServices;
        await using (var db = services.GetRequiredService<PublicOnlyDbContextFactory>().CreateDbContext())
        {
            if ((await PublicWalls.GrantAsync(db, wallId, ct)).Kind != WallReadGrantKind.Public
                || !await db.Boulders.AnyAsync(b => b.Id == boulderId && b.WallId == wallId, ct))
            {
                return Results.NotFound();
            }
        }

        await using (var root = services.GetRequiredService<RootDbContextFactory>().CreateDbContext())
        {
            if ((await GuestReports.BouldersAsync(root, wallId, ct)).Contains(boulderId))
            {
                return Results.NotFound();
            }
        }

        var visits = services.GetRequiredService<IVisitKeys>();
        var expiresAt = (services.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow().Add(DataProtectedVisitKeys.Lifetime);
        return Results.Ok(new PublicVisitResponse(visits.Issue(wallId), expiresAt));
    }
}
