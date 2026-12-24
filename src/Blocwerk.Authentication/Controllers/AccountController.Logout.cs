// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Authentication.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Authentication.Controllers;

/// <summary>
/// Signing out. A POST with an antiforgery token (the header's Logout button), or a GET carrying a
/// <see cref="LogoutTicket"/> the server minted for this account (a kiosk session ending, an account just deleted).
/// A signed-in browser without either signs nobody out: it gets a page that asks. A browser whose session is already
/// gone always completes, so the device still loses the remembered method and its cached assets.
/// </summary>
public partial class AccountController
{
    /// <summary>The header's Logout button.</summary>
    /// <remarks>
    /// The token is checked here rather than by the filter: a token minted while signed in no longer matches once the
    /// session has expired (a tab left open overnight, a kiosk member back after the idle release), and that sign-out
    /// must still finish rather than answer a bare 400.
    /// </remarks>
    [HttpPost("/account/logout")]
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> LogoutByForm()
    {
        if (User.Identity?.IsAuthenticated == true
            && !await HttpContext.RequestServices.GetRequiredService<IAntiforgery>().IsRequestValidAsync(HttpContext))
        {
            return ConfirmLogoutPage();
        }

        return await Logout();
    }

    /// <summary>Signs the session out and clears what belongs to it on this device.</summary>
    [NonAction]
    public async Task<IActionResult> Logout()
    {
        HttpContext.RequestServices.GetRequiredService<SessionRenewal>().SignOut(HttpContext);
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

        // Drop the remembered method so an explicit logout isn't immediately undone by silent re-auth.
        Response.Cookies.Delete(RememberedMethodCookie);

        // The boulder list's remembered filters (Blocwerk.Web BoulderListFilterCookie) are about this account ("done by
        // me", "my favourites"), so they leave the device with it.
        Response.Cookies.Delete("blocwerk-boulder-filters");

        // So does the page it opened last (Blocwerk.Web LastPageRedirect).
        Response.Cookies.Delete("blocwerk-last-page");

        // A kiosk session ending (release, idle) keeps the tablet's cache: every identity on it shares the wall's
        // partition, and nothing member-only is cached there (see SiteDataClearing).
        if (_kioskContext.IsKiosk)
        {
            return LocalRedirect("/");
        }

        // An account leaving the device: clear the HTTP cache of its private immutable assets. On a 200 page, since
        // WebKit ignores Clear-Site-Data on a redirect.
        return SiteDataClearing.SignedOutPage(Response, "/");
    }

    /// <summary>
    /// The sign-out a navigation can reach. Signed out already, or with a ticket for this session, it signs out; a
    /// signed-in browser without one gets a page with the sign-out button instead, so a link on a third-party page
    /// cannot end somebody's session. A page whose session is over comes here too (<paramref name="ended"/>): the browser
    /// may have signed in again since, in another tab, and that newer session is not the one that ended. Nor is one that
    /// another tab is just renewing (<see cref="SessionRenewal"/>): only the button or a ticket ends that.
    /// </summary>
    [HttpGet("/account/logout")]
    [AllowAnonymous]
    public async Task<IActionResult> LogoutByGet(
        [FromQuery(Name = LogoutTicket.QueryParameter)] string? ticket = null, [FromQuery] bool ended = false)
    {
        var awaited = SessionRenewal.AwaitedOf(HttpContext);
        if (ended && (User.Identity?.IsAuthenticated == true || awaited is not null))
        {
            return LocalRedirect("/");
        }

        if ((User.Identity?.IsAuthenticated != true && awaited is null) || _logoutTicket.IsValidFor(awaited ?? User, ticket))
        {
            return await Logout();
        }

        return ConfirmLogoutPage();
    }

    private ContentResult ConfirmLogoutPage()
    {
        var antiforgery = HttpContext.RequestServices.GetRequiredService<IAntiforgery>();
        var token = WebUtility.HtmlEncode(antiforgery.GetAndStoreTokens(HttpContext).RequestToken ?? string.Empty);
        Response.Headers.CacheControl = "no-store";
        return Content(ConfirmLogoutMarkup.Render(token), "text/html; charset=utf-8");
    }
}
