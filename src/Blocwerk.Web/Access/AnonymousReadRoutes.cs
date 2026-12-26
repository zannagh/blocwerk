// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;

namespace Blocwerk.Web.Access;

/// <summary>
/// The routes on which a signed-out caller only reads (so <see cref="AnonymousRequestMiddleware"/> stamps the request): the
/// wall data API, a beta video and its poster and HLS files, an avatar, and the share pages (a wall or a boulder opened with
/// a share token), where a circuit may also run, and the static pages of the public walls and gyms. Sign-in, pairing, join and every other route that writes without a user
/// are not here.
/// </summary>
public static partial class AnonymousReadRoutes
{
    private static readonly PathString WallApi = new("/api/walls");
    private static readonly PathString BetaVideoApi = new("/api/beta-videos");
    private static readonly PathString UserApi = new("/api/users");
    private static readonly PathString PublicPages = new("/public/walls");
    private static readonly PathString PublicGyms = new("/public/gyms");

    /// <summary>True for a GET or HEAD route that only reads for a signed-out caller.</summary>
    /// <param name="method">The request method.</param>
    /// <param name="path">The request path.</param>
    /// <returns>Whether the request is an anonymous read of a wall, a video, an avatar or a share page.</returns>
    public static bool IsRead(string method, PathString path) =>
        (HttpMethods.IsGet(method) || HttpMethods.IsHead(method))
        && (path.StartsWithSegments(WallApi)
            || path.StartsWithSegments(BetaVideoApi)
            || (path.StartsWithSegments(UserApi) && AvatarPath().IsMatch(path.Value ?? string.Empty))
            || IsSharePage(path)
            || PublicWallRedirect.TryLiveWall(path, out _)
            || path.StartsWithSegments(PublicPages)
            || path.StartsWithSegments(PublicGyms)
            || GymRead().IsMatch(path.Value ?? string.Empty));

    /// <summary>True for the share pages: a wall or a boulder opened with a share token (rendered, and possibly a circuit).</summary>
    /// <param name="path">The page path, with a leading slash.</param>
    /// <returns>Whether the path is a share page.</returns>
    public static bool IsSharePage(PathString path) => SharePath().IsMatch(path.Value ?? string.Empty);

    // Exactly the four signed-out gym routes: the floor plans' pictures under /api/gyms stay out.
    [GeneratedRegex(@"^/api/gyms(/[^/]+(/(sections|boulders)/[^/]+)?)?/visitor/?$", RegexOptions.IgnoreCase)]
    private static partial Regex GymRead();

    [GeneratedRegex(@"^/api/users/[^/]+/avatar/?$", RegexOptions.IgnoreCase)]
    private static partial Regex AvatarPath();

    [GeneratedRegex(@"^/walls/[^/]+(/boulders/[^/]+)?/shared/[^/]+(/.*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex SharePath();
}
