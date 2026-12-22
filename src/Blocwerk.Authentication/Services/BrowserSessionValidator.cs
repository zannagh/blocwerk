// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Authentication.Services;

/// <summary>
/// Refuses the cookie of a session that ended (<see cref="BrowserSessionCheck"/>), where the cookie is read: the one
/// place every request of a browser session passes, and no API key or linked app does.
/// </summary>
public static class BrowserSessionValidator
{
    /// <summary>
    /// The sign-in method a browser remembers. It goes with a refused session: the sign-in page would otherwise send the
    /// browser straight back to the provider, which signs it in again without a click.
    /// </summary>
    public const string RememberedMethodCookie = "bw_login_method";

    /// <summary>Wires the check into the cookie handler's options, after any existing validator.</summary>
    /// <param name="options">The cookie handler's options.</param>
    public static void Configure(CookieAuthenticationOptions options)
    {
        var inner = options.Events.OnValidatePrincipal;
        options.Events.OnValidatePrincipal = async context =>
        {
            await inner(context);
            await ValidateAsync(context);
        };
    }

    private static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        // Nobody left when a validator before this one refused.
        if (context.Principal is not { Identity.IsAuthenticated: true } principal)
        {
            return;
        }

        var check = context.HttpContext.RequestServices.GetRequiredService<BrowserSessionCheck>();
        var renewal = context.HttpContext.RequestServices.GetRequiredService<SessionRenewal>();
        var verdict = await check.JudgeAsync(principal);
        if (verdict == BrowserSessionVerdict.Live)
        {
            if (renewal.WasSignedOut(principal))
            {
                await SignOutReason.RejectAsync(context, Contracts.Assets.SignOutReasons.SignedOut);
                context.Response.Cookies.Delete(RememberedMethodCookie);
            }

            return;
        }

        if (verdict == BrowserSessionVerdict.Ended && await renewal.TrySpendAsync(context.HttpContext, principal))
        {
            return;
        }

        // Refused like any other, but this browser is about to get its new cookie: this answer must not delete it.
        if (verdict == BrowserSessionVerdict.Ended && renewal.Awaits(context.HttpContext, principal))
        {
            context.RejectPrincipal();
            return;
        }

        await SignOutReason.RejectAsync(context, verdict == BrowserSessionVerdict.AccountGone
            ? Contracts.Assets.SignOutReasons.Gone
            : Contracts.Assets.SignOutReasons.Forced);
        context.Response.Cookies.Delete(RememberedMethodCookie);
    }
}
