// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Services;
using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Feed;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Blocwerk.Web.Endpoints.Feed;

/// <summary>
/// Runs <see cref="FeedAccessGate"/> for a request, and answers its refusals: 401 <c>unauthenticated</c>, 403
/// <c>no-access</c>, 410 <c>account-gone</c> (<see cref="FeedRefusals"/>), each with a <see cref="FeedRefusal"/> body and
/// <c>Cache-Control: no-store</c>.
/// </summary>
internal static class FeedRequestAccess
{
    public static FeedCaller CallerOf(HttpContext http) =>
        new(
            http.User.Identity?.IsAuthenticated == true,
            http.User.IsApiKeyPrincipal(),
            http.User.IsDeviceKey(),
            http.User.GetApiKeyId());

    public static FeedSession SessionOf(HttpContext http) => new(
        CallerOf(http),
        http.RequestServices.GetRequiredService<ICurrentUserService>(),
        http.RequestServices.GetService<IKioskContext>(),
        http.RequestServices.GetService<IKioskKeyValidator>(),
        http.RequestServices.GetService<IDeviceKeyValidator>());

    public static async Task<FeedAccess> ForWallAsync(
        HttpContext http, Guid wallId, string? shareToken, CancellationToken ct, bool sections = false)
    {
        await using var db = http.RequestServices.GetRequiredService<RootDbContextFactory>().CreateDbContext();
        return await FeedAccessGate.ForWallAsync(
            db, wallId, shareToken, SessionOf(http), ct, http.RequestServices.GetService<PublicOnlyDbContextFactory>(), sections);
    }

    /// <summary>
    /// The viewer of a stream that is already open, decided again, or null when it is over. Its cookie was read when it
    /// began, so the browser session itself is asked here too: one that was ended since gets nothing more.
    /// </summary>
    public static async Task<FeedViewer?> AgainForWallAsync(HttpContext http, Guid wallId, string? shareToken, CancellationToken ct)
    {
        var isBrowserSession = http.User.Identity is { IsAuthenticated: true, AuthenticationType: CookieAuthenticationDefaults.AuthenticationScheme };
        if (isBrowserSession
            && http.RequestServices.GetService<BrowserSessionCheck>() is { } sessions
            && await sessions.JudgeAsync(http.User) != BrowserSessionVerdict.Live)
        {
            return null;
        }

        return (await ForWallAsync(http, wallId, shareToken, ct, sections: true)).Viewer;
    }

    public static Task<FeedAccess> ForSelfAsync(HttpContext http) =>
        FeedAccessGate.ForSelfAsync(SessionOf(http), http.RequestAborted);

    public static IResult Refused(HttpContext http, FeedAccessRefusal refusal)
    {
        NoStore(http);
        return refusal switch
        {
            FeedAccessRefusal.Unauthenticated => Unauthenticated(http),
            FeedAccessRefusal.AccountGone => Refusal(FeedRefusals.AccountGone, StatusCodes.Status410Gone),
            _ => Refusal(FeedRefusals.NoAccess, StatusCodes.Status403Forbidden),
        };
    }

    /// <summary>
    /// <see cref="Refused"/> for a route a stranger may probe: a cookie or anonymous caller who is told "not allowed" for an
    /// existing wall gets the 404 a missing wall gets, so the status does not tell whether a wall id exists. A key (the
    /// companion app) and a kiosk tablet keep the 403 they read as "no longer yours".
    /// </summary>
    public static IResult RefusedAsMissing(HttpContext http, FeedAccessRefusal refusal)
    {
        if (refusal != FeedAccessRefusal.NoAccess || CallerOf(http).IsApiKey
            || http.RequestServices.GetService<IKioskContext>() is { IsKiosk: true })
        {
            return Refused(http, refusal);
        }

        NoStore(http);
        return Results.NotFound();
    }

    /// <summary>Feed answers are per viewer and per moment: never stored by the browser or a proxy.</summary>
    public static void NoStore(HttpContext http) => http.Response.Headers.CacheControl = "no-store";

    /// <summary>
    /// The body of a 401 the authorization policy answers before a feed handler runs (the cookie challenge), so a
    /// signed-out client reads the same <c>unauthenticated</c> refusal either way.
    /// </summary>
    public static Task WriteChallengeAsync(HttpResponse response)
    {
        response.StatusCode = StatusCodes.Status401Unauthorized;
        response.Headers.CacheControl = "no-store";
        SignOutReason.Stamp(response.HttpContext);
        return response.WriteAsJsonAsync(new FeedRefusal(FeedRefusals.Unauthenticated, SignOutReason.Of(response.HttpContext)), FeedJson.Options);
    }

    // A 401 says why nobody is signed in, in the body and the header (SignOutReasons): `expired` locks a u- device.
    private static IResult Unauthenticated(HttpContext http)
    {
        SignOutReason.Stamp(http);
        return Results.Json(new FeedRefusal(FeedRefusals.Unauthenticated, SignOutReason.Of(http)), FeedJson.Options, statusCode: StatusCodes.Status401Unauthorized);
    }

    private static IResult Refusal(string error, int status) =>
        Results.Json(new FeedRefusal(error), FeedJson.Options, statusCode: status);
}
