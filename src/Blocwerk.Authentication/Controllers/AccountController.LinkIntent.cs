// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;

namespace Blocwerk.Authentication.Controllers;

/// <summary>
/// The link-intent cookie of <see cref="AccountController"/>: who started a link, for which provider and on which
/// round trip, sealed and short-lived.
/// </summary>
public partial class AccountController
{
    private const string LinkIntentPurpose = "Blocwerk.AccountLink.v1";
    // One link intent per round trip, named after a hash of its state (see OAuthRoundTripCookie.StateHash), so a link
    // started in one tab never overwrites, or is overwritten by, a link started in another.
    private const string LinkIntentCookiePrefix = "bw_link_intent_";
    private static readonly TimeSpan LinkIntentTtl = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Reads and validates the link-intent cookie against the callback it arrived on. Returns false
    /// (and leaves the login path untouched) when the cookie is absent, tampered, malformed, expired,
    /// or belongs to a DIFFERENT round trip.
    /// </summary>
    /// <remarks>
    /// A mismatched intent is left in place, as the step-up's is: the tab that started it may still
    /// come back and finish, and it expires on its own within ten minutes either way.
    /// </remarks>
    private bool TryReadLinkIntent(string callbackState, out Guid userId, out string provider)
    {
        userId = Guid.Empty;
        provider = string.Empty;

        if (string.IsNullOrEmpty(callbackState))
        {
            return false;
        }

        if (!Request.Cookies.TryGetValue(LinkIntentCookieName(callbackState), out var raw) || string.IsNullOrEmpty(raw))
        {
            return false;
        }

        try
        {
            var decoded = _linkProtector.Unprotect(raw);
            var parts = decoded.Split('|');
            if (parts.Length != 4
                || !Guid.TryParseExact(parts[0], "N", out var parsedUser)
                || !long.TryParse(parts[2], out var expiresAtUnix))
            {
                return false;
            }

            if (!string.Equals(parts[3], callbackState, StringComparison.Ordinal))
            {
                return false;
            }

            if (DateTimeOffset.FromUnixTimeSeconds(expiresAtUnix) < DateTimeOffset.UtcNow)
            {
                return false;
            }

            userId = parsedUser;
            provider = parts[1];
            return true;
        }
        catch (Exception)
        {
            // A bad/tampered cookie must never break login — fall through to the normal path.
            return false;
        }
    }

    private static string LinkIntentCookieName(string state) =>
        LinkIntentCookiePrefix + OAuth.OAuthRoundTripCookie.StateHash(state);

    private CookieOptions LinkIntentCookieOptions() => new()
    {
        HttpOnly = true,
        Secure = Request.IsHttps,
        SameSite = SameSiteMode.Lax,
        IsEssential = true,
        MaxAge = LinkIntentTtl,
        Path = "/",
    };

    private CookieOptions LinkIntentCookieDeleteOptions() => new()
    {
        HttpOnly = true,
        Secure = Request.IsHttps,
        SameSite = SameSiteMode.Lax,
        IsEssential = true,
        Path = "/",
    };
}
