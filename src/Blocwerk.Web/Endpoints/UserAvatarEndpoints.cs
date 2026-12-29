using System.Security.Claims;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// Serves a user's avatar image bytes to a browser. Avatars are public profile data (rendered next
/// to a member's name across cards, comments and leaderboards), so ANY caller — signed in or not —
/// may fetch any user's avatar; 404 when the user has none.
/// </summary>
/// <remarks>
/// <para>
/// Deliberately anonymous, not an oversight. Two shipped features render avatars to a caller with
/// no session: an anonymous share-token boulder page shows the activity feed's per-row avatars
/// (<c>BoulderActivityFeed</c>), and the kiosk user picker shows a face for
/// every wall member BEFORE anybody has picked themselves (<c>KioskUsers</c>). Requiring
/// authorization here would break both with broken-image icons.
/// </para>
/// <para>
/// What that concedes is an existence-and-size oracle on a user id: an anonymous caller who already
/// knows a GUID learns whether that user exists with an avatar, and its byte length via the ETag.
/// Guessing the GUID is the barrier, and the same fact is readable from any wall page the caller
/// can already see. Closing it properly means scoping the route to a wall/share context rather than
/// bolting on <c>RequireAuthorization</c>.
/// </para>
/// <para>
/// The route sits under <c>/api</c>, which is a prefix on which an API key is allowed to
/// authenticate, but this is a browser route: an API-key principal is rejected outright, exactly as
/// the wall photo routes do (see <see cref="WallPhotoEndpoints"/>).
/// </para>
/// </remarks>
public static class UserAvatarEndpoints
{
    public static void MapUserAvatars(this WebApplication app)
    {
        app.MapMethods("/api/users/{userId:guid}/avatar", [HttpMethods.Get, HttpMethods.Head], async (
            Guid userId,
            ClaimsPrincipal user,
            HttpContext http,
            IDbContextFactory<BlocwerkDbContext> dbContextFactory) =>
        {
            if (user.IsApiKeyPrincipal())
            {
                return Results.NotFound();
            }

            await using var db = await dbContextFactory.CreateDbContextAsync();

            // Metadata first, bytes second. Length is a server-side length(bytea), so a browser that
            // already holds this avatar is answered with a 304 off this row alone — an avatar is
            // rendered beside every name on a page, and these blobs run to megabytes.
            var avatar = await db.Users
                .AsNoTracking()
                .Where(u => u.Id == userId && u.AvatarImage != null)
                .Select(u => new { Length = u.AvatarImage!.Length, u.AvatarContentType, u.AvatarSha256 })
                .FirstOrDefaultAsync();

            if (avatar is null || avatar.Length == 0)
            {
                return Results.NotFound();
            }

            var etag = AvatarEtag(userId, avatar.Length, avatar.AvatarContentType, avatar.AvatarSha256);

            return await ImageResponse.ConditionalAsync(
                http,
                etag,
                avatar.AvatarContentType,
                avatar.Length,
                () => db.Users
                    .AsNoTracking()
                    .Where(u => u.Id == userId)
                    .Select(u => u.AvatarImage)
                    .FirstOrDefaultAsync());
        }).DenyApiKeyPrincipals()
            .WithMetadata(new OpenApiAppRouteAttribute())
            .Produces<Stream>(StatusCodes.Status200OK, "application/octet-stream")
            .Produces(StatusCodes.Status404NotFound);
    }

    /// <summary>
    /// The avatar's validator: its content hash once the row has one, so any replacement, however close in size,
    /// moves it. Until then the stored size and type, which miss only a replacement that re-encodes to the identical
    /// byte count. Either way the avatar stays <c>no-cache</c> and off the hashed routes: an erasure or a
    /// new avatar must show on the next revalidation, never a year later.
    /// </summary>
    internal static string AvatarEtag(Guid userId, int length, string? contentType, byte[]? sha) =>
        sha is null ? ImageResponse.Etag(userId, length, contentType) : $"\"{ContentHash.ToHex(sha)}\"";
}
