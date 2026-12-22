using Blocwerk.Authentication.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Blocwerk.Authentication.Controllers;

/// <summary>
/// TOTP challenge half of <see cref="AccountController"/>. Sits between a verified password and the
/// actual sign-in: the password endpoint hands off here with a signed, short-lived, single-use
/// "pending" cookie, and only a valid code completes the same sign-in the password path would have.
/// </summary>
public partial class AccountController
{
    private const string TotpPendingPurpose = "Blocwerk.TotpPending.v1";
    private const string TotpPendingCookieName = "bw_totp_pending";

    // A small cap so a stolen/guessed 6-digit code can't be brute-forced within the 5-minute window.
    // The counter rides inside the (signed) cookie, so it can't be reset by clearing client state.
    private const int MaxTotpAttempts = 5;

    private static readonly TimeSpan TotpPendingTtl = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Verifies the 6-digit challenge code. Reads AND deletes the pending cookie up front (single use),
    /// re-loads the user, and on a valid code completes the same persistent sign-in the password path
    /// builds. Every failure funnels into one generic error that never reveals which step failed; on a
    /// wrong-but-not-exhausted attempt the cookie is re-issued (attempt counter bumped) so a fat-finger
    /// gets another try without a fresh password entry.
    /// </summary>
    [HttpPost("/account/totp/verify")]
    [AllowAnonymous]
    [EnableRateLimiting(WebPasswordSignInRateLimit.Policy)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TotpVerify([FromForm] string? code)
    {
        // Single-use: drop the pending cookie before doing anything so a replay can't reuse it.
        var pending = ReadTotpPending();
        Response.Cookies.Delete(TotpPendingCookieName, TotpPendingCookieDeleteOptions());

        if (pending is null)
        {
            // Over the challenge's time limit: the cookie held the box's state, so the box comes back unticked.
            return TotpFailure(returnUrl: null, keepSignedIn: false);
        }

        // The account re-read, the lockout, the code, the replay guard and the success write live in
        // PasswordCredentialCheck, shared with the companion app's password sign-in.
        var (outcome, user) = await _credentials.CheckTotpAsync(pending.UserId, code, pending.SessionsEndedAt);
        if (outcome == Services.TotpCheckOutcome.Passed && user is not null)
        {
            return await CompletePasswordSignInAsync(user, pending.ReturnUrl, pending.IsPersistent);
        }

        if (outcome != Services.TotpCheckOutcome.WrongCode)
        {
            return TotpFailure(pending.ReturnUrl, pending.IsPersistent);
        }

        // A wrong code already counted toward the persisted, per-user lockout (the security cap).
        // Then allow a few more tries within the same window by re-issuing the cookie with the attempt
        // counter advanced (a fat-finger UX affordance only), and bounce back to the challenge with a
        // generic error. Once the cap is hit the bridge is gone (cookie already deleted) and the user
        // must start from the password.
        var next = pending with { Attempts = pending.Attempts + 1 };
        if (next.Attempts < MaxTotpAttempts)
        {
            IssueTotpPendingCookie(next);
            var challenge = "/account/totp?terror=1";
            if (!string.IsNullOrEmpty(next.ReturnUrl))
            {
                challenge += $"&returnUrl={Uri.EscapeDataString(next.ReturnUrl)}";
            }

            return Redirect(challenge);
        }

        return TotpFailure(pending.ReturnUrl, pending.IsPersistent);
    }

    /// <summary>
    /// Writes the signed, short-lived pending marker (<see cref="Services.TotpPending"/>) that
    /// bridges a verified password to the TOTP challenge.
    /// </summary>
    private void IssueTotpPendingCookie(Services.TotpPending pending) => Response.Cookies.Append(
        TotpPendingCookieName,
        _totpPendingProtector.Protect(pending.Write(DateTimeOffset.UtcNow.Add(TotpPendingTtl))),
        TotpPendingCookieOptions());

    /// <summary>Reads the pending cookie: null when it is absent, tampered, malformed or expired.</summary>
    private Services.TotpPending? ReadTotpPending()
    {
        if (!Request.Cookies.TryGetValue(TotpPendingCookieName, out var raw) || string.IsNullOrEmpty(raw))
        {
            return null;
        }

        try
        {
            var pending = Services.TotpPending.Read(_totpPendingProtector.Unprotect(raw), DateTimeOffset.UtcNow);

            // Only ever honour a local returnUrl — the same guard the password endpoint applies.
            return pending is { ReturnUrl: { } target } && !Url.IsLocalUrl(target) ? pending with { ReturnUrl = null } : pending;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // Generic challenge failure: back to the sign-in page, which says to start again. One answer for every cause, so
    // a caller can never tell a bad code from a lost/expired session.
    private IActionResult TotpFailure(string? returnUrl, bool keepSignedIn)
    {
        var target = keepSignedIn ? "/oauth-select?perror=code" : "/oauth-select?perror=code&keep=0";
        if (!string.IsNullOrEmpty(returnUrl))
        {
            target += $"&returnUrl={Uri.EscapeDataString(returnUrl)}";
        }

        return Redirect(target);
    }

    private CookieOptions TotpPendingCookieOptions() => new()
    {
        HttpOnly = true,
        Secure = Request.IsHttps,
        SameSite = SameSiteMode.Lax,
        IsEssential = true,
        MaxAge = TotpPendingTtl,
        Path = "/",
    };

    private CookieOptions TotpPendingCookieDeleteOptions() => new()
    {
        HttpOnly = true,
        Secure = Request.IsHttps,
        SameSite = SameSiteMode.Lax,
        IsEssential = true,
        Path = "/",
    };
}
