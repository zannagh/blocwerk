using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Entities;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;

namespace Blocwerk.Authentication.Authorization;

/// <summary>
/// The request paths on which an API key is allowed to authenticate at all, and the scheme
/// selection that enforces it.
/// </summary>
/// <remarks>
/// An API key is a long-lived secret that lives on a Raspberry Pi bolted to a climbing wall, so it
/// must be assumed to leak. Without a path gate the key would authenticate the app's DEFAULT
/// scheme on every request — Blazor pages and the browser's own <c>/api/offline</c> routes
/// included — which would turn a device key into a full login for its owner. The key therefore
/// only ever produces a principal on the machine-facing route families below; everywhere else
/// the bearer is simply ignored and the request stays anonymous.
/// </remarks>
public static class ApiKeySurface
{
    /// <summary>Wall-scoped machine routes: temperature, images, gallery reads.</summary>
    public const string WallApiPrefix = "/api/walls";

    /// <summary>User-scoped machine routes: the personal REST API.</summary>
    public const string UserApiPrefix = "/api/v1";

    /// <summary>
    /// Wall capture drafts (the walk-along video upload). Its endpoint admits a personal key only,
    /// through <see cref="BlocwerkPolicies.HumanOrUserApiKey"/>; the capture service then applies the
    /// cookie user's own gates (wall admin, not a kiosk, own open draft).
    /// </summary>
    public const string CapturesApiPrefix = "/api/captures";

    /// <summary>
    /// The wall update's file drop (<c>/api/refreshes/{id}/files</c>). Like the capture video, its endpoint admits
    /// a personal key with write access only, through <see cref="BlocwerkPolicies.HumanOrUserApiKey"/>; the
    /// refresh service then applies the cookie user's own gates (wall admin, not a kiosk, run still uploading).
    /// </summary>
    public const string RefreshesApiPrefix = "/api/refreshes";

    /// <summary>Every prefix an API key may authenticate under. Deliberately not /api/offline.</summary>
    public static readonly IReadOnlyList<string> AllowedPrefixes =
        [WallApiPrefix, UserApiPrefix, CapturesApiPrefix, RefreshesApiPrefix];

    /// <summary>True when the path belongs to the machine-facing API surface.</summary>
    public static bool Covers(PathString path)
    {
        foreach (var prefix in AllowedPrefixes)
        {
            if (path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// True when the endpoint the request resolved to opted into authorization explicitly, i.e.
    /// carries <c>[Authorize]</c>/<c>RequireAuthorization</c> metadata.
    /// </summary>
    /// <remarks>
    /// The allowed prefixes are open by default: anything mounted under them authenticates API
    /// keys, and only the endpoint's own authorization metadata narrows that down. An endpoint
    /// without any is one nobody considered when writing it, so an API key must not be able to
    /// resolve a user through it.
    /// </remarks>
    public static bool HasExplicitAuthorization(HttpContext context)
    {
        var endpoint = context.GetEndpoint();
        if (endpoint is null)
        {
            return false;
        }

        return endpoint.Metadata.GetMetadata<IAuthorizeData>() is not null;
    }

    /// <summary>
    /// Picks the scheme the policy scheme forwards a request to. A bearer is an API key or nothing, and
    /// an API key is only honoured on <see cref="AllowedPrefixes"/>: there the API-key scheme judges
    /// every bearer, and one that is no key ends in its 401. Anywhere else a bearer falls through to the
    /// cookie scheme, which it cannot satisfy, so the request is whatever its cookie makes it.
    /// </summary>
    public static string SelectScheme(HttpContext context)
    {
        var authHeader = context.Request.Headers.Authorization.FirstOrDefault();
        if (string.IsNullOrEmpty(authHeader)
            || !authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return CookieAuthenticationDefaults.AuthenticationScheme;
        }

        var bearer = authHeader["Bearer ".Length..].TrimStart();

        // A 3D runner key names a machine, never a user: it authenticates nothing here (the runner
        // API checks it itself).
        if (bearer.StartsWith(GpuRunner.TokenPrefix, StringComparison.Ordinal))
        {
            return CookieAuthenticationDefaults.AuthenticationScheme;
        }

        return Covers(context.Request.Path)
            ? ApiKeyAuthenticationHandler.SchemeName
            : CookieAuthenticationDefaults.AuthenticationScheme;
    }
}
