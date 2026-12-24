// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Authentication.Controllers;

/// <summary>The one browser that stays signed in after it set a new password (<see cref="SessionRenewal"/>).</summary>
public partial class AccountController
{
    /// <summary>
    /// Writes a new cookie for the session of this request, the same but for when it began. The ticket was spent where
    /// the cookie is read; without one, this only leads on: a signed-in browser to the profile, any other to the
    /// signed-out page.
    /// </summary>
    [HttpGet(SessionRenewal.Path)]
    [AllowAnonymous]
    public async Task<IActionResult> RenewSession()
    {
        Response.Headers.CacheControl = "no-store";
        var session = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        if (session is not { Succeeded: true, Principal: { } principal })
        {
            return LocalRedirect("/account/logout?ended=true");
        }

        if (!SessionRenewal.IsDue(HttpContext))
        {
            return LocalRedirect("/profile?tab=account");
        }

        // A kept sign-in ends when it would have; one for this visit gets the handler's usual window again.
        var kept = session.Properties is { IsPersistent: true };
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal, new AuthenticationProperties
        {
            IsPersistent = kept,
            ExpiresUtc = kept ? session.Properties!.ExpiresUtc : null,
            AllowRefresh = session.Properties?.AllowRefresh,
        });
        if (!HttpContext.RequestServices.GetRequiredService<SessionRenewal>().Complete(HttpContext, principal))
        {
            // Signed out in another tab while this was under way.
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return LocalRedirect("/account/logout?ended=true");
        }

        return LocalRedirect("/profile?tab=account&saved=password");
    }
}
