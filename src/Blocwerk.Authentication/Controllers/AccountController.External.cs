// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Authentication.Controllers;

/// <summary>Where a sign-in with GitHub, Google or Microsoft starts.</summary>
public partial class AccountController
{
    /// <summary>
    /// The provider buttons on <c>/oauth-select</c>: a form POST with an antiforgery token, carrying the "remember my
    /// sign-in method" choice. A single server round trip that redirects to the provider, with no Blazor circuit.
    /// </summary>
    /// <remarks>
    /// The choice lives here, behind antiforgery, because it changes what a later visit to <c>/account/login</c> does
    /// on its own: a third-party page must not be able to set or clear it with a top-level navigation.
    /// </remarks>
    [HttpPost("/account/external")]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public IActionResult ExternalLoginPost(
        [FromForm] string provider,
        [FromForm] string? returnUrl = null,
        [FromForm] string? remember = null,
        [FromForm] bool keepSignedIn = false)
    {
        if (GetProviderAuthConfig(provider) is null)
        {
            return Redirect("/oauth-select");
        }

        // This is the only point that reliably knows both the provider and the choice: the OAuth state is consumed
        // upstream by /oauth-callback, so it is already gone by the time /account/callback runs. An unchecked box
        // submits nothing, which is an explicit "no".
        // Also accept the old field from a sign-in page opened before deployment.
        var persistent = keepSignedIn || remember is "1" or "true";
        if (persistent)
        {
            Response.Cookies.Append(RememberedMethodCookie, provider, RememberedMethodCookieOptions());
        }
        else
        {
            Response.Cookies.Delete(RememberedMethodCookie);
        }

        return StartExternalLogin(provider, returnUrl, persistent);
    }

    /// <summary>
    /// The silent re-auth path: <c>/account/login</c> redirects here for a remembered provider. It leaves the
    /// remembered choice as it is, whatever the query says, and never lets the sign-in it starts count towards
    /// remembering a provider: a navigation from a third-party page can reach this.
    /// </summary>
    [HttpGet("/account/external")]
    [AllowAnonymous]
    public IActionResult ExternalLogin([FromQuery] string provider, [FromQuery] string? returnUrl = null)
    {
        if (GetProviderAuthConfig(provider) is null)
        {
            return Redirect("/oauth-select");
        }

        return StartExternalLogin(provider, returnUrl);
    }

    private IActionResult StartExternalLogin(string provider, string? returnUrl, bool persistent = false)
    {
        if (!string.IsNullOrEmpty(returnUrl))
        {
            TempData["ReturnUrl"] = returnUrl;
        }

        var state = BeginRoundTrip(provider, persistent);
        return RedirectToProviderOr(provider, state, "/oauth-select");
    }
}
