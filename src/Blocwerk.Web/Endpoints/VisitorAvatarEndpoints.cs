// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Assets.Resolution;
using Blocwerk.Core.Data;
using Blocwerk.Core.Public;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// <c>GET /api/walls/{wallId}/visits/{visit}/avatars/{handle}</c>: a person's picture for one visit to a public wall.
/// The route is wall-scoped and takes the visit's opaque handle, never a user id: the handle is a keyed hash under the
/// visit's server-side secret, so it cannot be computed from an id, turned back into one, or used on the next visit. Someone who shares their
/// info is served their picture with its metadata removed; everyone else a blurred image the server makes for this visit
/// (<see cref="HiddenAvatar"/>), so their original never reaches a visitor. The visit is a sealed, expiring token the
/// server issued for this wall (<see cref="IVisitKeys"/>); any other text in its place opens nothing. Every refusal is the same 404.
/// </summary>
public static class VisitorAvatarEndpoints
{
    /// <summary>The route.</summary>
    public const string Route = "/api/walls/{wallId:guid}/visits/{visit}/avatars/{handle}";

    private const string Jpeg = "image/jpeg";
    private const int HandleLength = 32;

    /// <summary>Maps the route.</summary>
    /// <param name="app">The app.</param>
    public static void MapVisitorAvatars(this WebApplication app)
    {
        app.MapGet(Route, HandleAsync)
            .RequireAuthorization(BlocwerkPolicies.PublicRead)
            .DenyApiKeyPrincipals()
            .RequireAnonymousReadRateLimit();
    }

    internal static async Task<IResult> HandleAsync(Guid wallId, string visit, string handle, HttpContext http, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = AssetResponse.NoStoreCacheControl;
        var services = http.RequestServices;
        if (services.GetRequiredService<IVisitKeys>().Open(visit, wallId) is not { } key
            || handle.Length != HandleLength
            || !await IsPublicAsync(services.GetRequiredService<PublicOnlyDbContextFactory>(), wallId, ct))
        {
            return Results.NotFound();
        }

        // Whose handle it is comes from the visit's kept map (one lookup, the same time for everyone); whether and how
        // the person is shown is read now, so a withdrawn consent or a left wall counts at once.
        await using var db = services.GetRequiredService<RootDbContextFactory>().CreateDbContext();
        if (await services.GetRequiredService<VisitHandles>().FindAsync(key, handle) is not { } userId
            || await PublicPeople.OneAsync(db, wallId, userId, ct) is not { HasAvatar: true } person)
        {
            return Results.NotFound();
        }

        // This visit's blur is kept per visit and handle only, never under the picture's hash (the same image must not
        // turn up on another visit or wall), and it is looked for before the picture is read.
        var blurKey = $"blur-{wallId:N}-{key.CacheName}-{handle}";
        if (!person.Shares && PublicPhotoCleaner.Find(blurKey) is { } kept)
        {
            return Results.File(kept, HiddenAvatar.ContentType);
        }

        var avatar = await db.Users.AsNoTracking()
            .Where(u => u.Id == person.Id && u.AvatarImage != null)
            .Select(u => new { u.AvatarImage, u.AvatarContentType })
            .FirstOrDefaultAsync(ct);
        if (avatar?.AvatarImage is not { } original)
        {
            return Results.NotFound();
        }

        // By consent: the picture itself without its metadata, or this visit's blur of it.
        var bytes = person.Shares
            ? PublicPhotoCleaner.Clean("avatar-" + ContentHash.ToHex(ContentHash.Of(original)), original)
            : PublicPhotoCleaner.GetOrMake(blurKey, () => HiddenAvatar.For(original, key, person.Id));
        return bytes is null
            ? Results.NotFound()
            : Results.File(bytes, person.Shares ? avatar.AvatarContentType ?? Jpeg : HiddenAvatar.ContentType);
    }

    private static async Task<bool> IsPublicAsync(PublicOnlyDbContextFactory publicReads, Guid wallId, CancellationToken ct)
    {
        await using var db = publicReads.CreateDbContext();
        return (await PublicWalls.GrantAsync(db, wallId, ct)).Kind == WallReadGrantKind.Public;
    }
}
