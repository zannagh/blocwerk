using Blocwerk.Authentication.Endpoints;
using Blocwerk.Authentication.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Blocwerk.Authentication.Controllers;

/// <summary>
/// Password-login endpoint. Authenticates an EXISTING user by their login username or confirmed e-mail address
/// (the form's one <c>username</c> field) + password. It never creates a user and never reveals whether a name exists.
/// </summary>
public partial class AccountController
{
    [HttpPost("/account/password")]
    [AllowAnonymous]
    [EnableRateLimiting(WebPasswordSignInRateLimit.Policy)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PasswordLogin(
        [FromForm] string? username,
        [FromForm] string? password,
        [FromForm] bool keepSignedIn = false,
        [FromForm] string? returnUrl = null)
    {
        // Only ever honour a local returnUrl (LocalRedirect guards the return leg too).
        if (!string.IsNullOrEmpty(returnUrl) && !Url.IsLocalUrl(returnUrl))
        {
            returnUrl = null;
        }

        // The lookup, the timing equaliser, the lockout and the password verify live in PasswordCredentialCheck, shared
        // with the companion app's password sign-in. A missing user, a missing password, a locked account and a wrong
        // password all come back as the same Failed: no user enumeration.
        var check = await _credentials.CheckPasswordAsync(username, password);
        if (check.User is not { } user)
        {
            return PasswordFailure(returnUrl, keepSignedIn);
        }

        // TOTP SEAM: the password is now verified. If the user has a second factor enabled, do NOT sign
        // in here — stash a signed, single-use "password ok, awaiting TOTP" marker (userId + returnUrl)
        // and hand off to the TOTP challenge, which completes the SAME sign-in once a code checks out.
        // This marker is the ONLY bridge to the challenge: no code is accepted without a password success.
        // The lockout is cleared only once the code checks out, so the password alone never resets the count of
        // wrong codes.
        if (check.Outcome == PasswordCheckOutcome.TotpRequired)
        {
            IssueTotpPendingCookie(new TotpPending(user.Id, user.SessionsEndedAt, returnUrl, keepSignedIn));
            return Redirect("/account/totp");
        }

        return await CompletePasswordSignInAsync(user, returnUrl, keepSignedIn);
    }

    /// <summary>
    /// Signs the user in with the password login's cookie principal + persistent properties. Shared by
    /// the no-second-factor path above and the successful TOTP challenge, so both produce the exact same
    /// session.
    /// </summary>
    internal async Task<IActionResult> CompletePasswordSignInAsync(
        Core.Entities.User user, string? returnUrl, bool isPersistent)
    {
        // The "uid"-claim cookie principal, the persistent/session properties ("keep me signed in") and
        // the returning-visitor marker all live in UserCookieSignIn, so the API-key login and the dev
        // login produce this exact session too. Provider-usage counting is OAuth-only and stays in
        // Callback.
        await UserCookieSignIn.SignInAsync(HttpContext, user, isPersistent);

        if (!isPersistent)
        {
            Response.Cookies.Delete(RememberedMethodCookie);
        }

        var target = await ByWayOfNoticeAsync(user.Id, string.IsNullOrEmpty(returnUrl) ? "/walls" : returnUrl);
        return LocalRedirect(AppleConfirmationDue(user.Id) ? AppleConfirmPage(target) : target);
    }

    // Generic failure: back to the sign-in page with a non-specific error. Never distinguishes
    // "no such user" from "wrong password".
    private IActionResult PasswordFailure(string? returnUrl, bool keepSignedIn)
    {
        var target = keepSignedIn ? "/oauth-select?perror=1" : "/oauth-select?perror=1&keep=0";
        if (!string.IsNullOrEmpty(returnUrl))
        {
            target += $"&returnUrl={Uri.EscapeDataString(returnUrl)}";
        }

        return RedirectLocalOr(target);
    }
}
