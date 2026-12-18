// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using System.Text;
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
/// The route is wall-scoped and takes the visit's opaque handle, never a user id: the handle is a keyed hash of the visit
/// and the person, so it cannot be turned back into an id and is worthless on the next visit. Someone who shares their
/// info is served their picture with its metadata removed; everyone else a blurred image the server makes
/// (<see cref="BlurredAvatar"/>), so their original never reaches a visitor. Every refusal is the same 404.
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
            .RequireAuthorization(BlocwerkPolicies.WallSync)
            .DenyApiKeyPrincipals()
            .RequireAnonymousReadRateLimit();
    }

    internal static async Task<IResult> HandleAsync(Guid wallId, string visit, string handle, HttpContext http, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = AssetResponse.NoStoreCacheControl;
        var services = http.RequestServices;
        if (VisitKey.TryParse(visit) is not { } key
            || handle.Length != HandleLength
            || !await IsPublicAsync(services.GetRequiredService<PublicOnlyDbContextFactory>(), wallId, ct))
        {
            return Results.NotFound();
        }

        await using var db = services.GetRequiredService<RootDbContextFactory>().CreateDbContext();
        var asked = Encoding.ASCII.GetBytes(handle);
        var person = (await PublicPeople.OfWallAsync(db, wallId, ct))
            .FirstOrDefault(p => p.HasAvatar && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(VisitorIdentities.HandleOf(key, p.Id)), asked));
        if (person is null)
        {
            return Results.NotFound();
        }

        var avatar = await db.Users.AsNoTracking()
            .Where(u => u.Id == person.Id && u.AvatarImage != null)
            .Select(u => new { u.AvatarImage, u.AvatarContentType })
            .FirstOrDefaultAsync(ct);
        if (avatar?.AvatarImage is not { } original)
        {
            return Results.NotFound();
        }

        // By consent: the picture itself without its metadata, or an image the server makes from it.
        var sha = ContentHash.ToHex(ContentHash.Of(original))!;
        var bytes = person.Shares
            ? PublicPhotoCleaner.Clean("avatar-" + sha, original)
            : PublicPhotoCleaner.GetOrMake("blurred-" + sha, () => BlurredAvatar.Make(original));
        return bytes is null ? Results.NotFound() : Results.File(bytes, person.Shares ? avatar.AvatarContentType ?? Jpeg : Jpeg);
    }

    private static async Task<bool> IsPublicAsync(PublicOnlyDbContextFactory publicReads, Guid wallId, CancellationToken ct)
    {
        await using var db = publicReads.CreateDbContext();
        return (await PublicWalls.GrantAsync(db, wallId, ct)).Kind == WallReadGrantKind.Public;
    }
}
