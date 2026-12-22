// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Authentication.Services;

/// <summary>
/// When a browser session began, as a claim in its cookie. Written by the cookie handler at every sign-in, whichever
/// way it was made, and not when a cookie is only renewed. <see cref="AuthFreshness"/> is something else: it is there
/// for provider sign-ins only and decides who may create an account.
/// </summary>
public static class BrowserSessionStart
{
    /// <summary>The claim: Unix milliseconds.</summary>
    public const string ClaimType = "bw_session_started";

    /// <summary>Stamps every sign-in through the cookie handler, after any existing handler.</summary>
    /// <param name="options">The cookie handler's options.</param>
    public static void Configure(CookieAuthenticationOptions options)
    {
        var inner = options.Events.OnSigningIn;
        options.Events.OnSigningIn = async context =>
        {
            await inner(context);
            var clock = context.HttpContext.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System;
            Stamp(context.Principal, clock.GetUtcNow());
        };
    }

    /// <summary>Whether the session began after <paramref name="ended"/>. One that doesn't say when it began did not.</summary>
    /// <param name="principal">The session.</param>
    /// <param name="ended">The moment all earlier sessions ended.</param>
    /// <returns>True when it is younger.</returns>
    public static bool IsAfter(ClaimsPrincipal principal, DateTimeOffset ended) =>
        long.TryParse(principal.FindFirst(ClaimType)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var started)
        && started > ended.ToUnixTimeMilliseconds();

    private static void Stamp(ClaimsPrincipal? principal, DateTimeOffset now)
    {
        if (principal?.Identity is not ClaimsIdentity identity)
        {
            return;
        }

        foreach (var old in identity.FindAll(ClaimType).ToList())
        {
            identity.RemoveClaim(old);
        }

        identity.AddClaim(new Claim(ClaimType, now.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture)));
    }
}
