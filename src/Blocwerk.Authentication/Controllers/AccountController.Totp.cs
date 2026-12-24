using Blocwerk.Authentication.Endpoints;
using Blocwerk.Core.SecondFactor;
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
    // A small cap so a stolen/guessed 6-digit code can't be brute-forced within the 5-minute window.
    // The counter rides inside the (signed) cookie, so it can't be reset by clearing client state.
    private const int MaxTotpAttempts = Core.Services.WrongTryLimit.Tries;

    private static readonly TimeSpan TotpPendingTtl = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Verifies the authenticator's 6-digit code, or a recovery code. Reads AND deletes the pending cookie up front (single use),
    /// re-loads the user, and on a valid code completes the same persistent sign-in the password path
    /// builds. Every failure funnels into one generic error that never reveals which step failed; on a
    /// wrong-but-not-exhausted attempt the cookie is re-issued (attempt counter bumped) so a fat-finger
    /// gets another try without a fresh password entry.
    /// </summary>
    [HttpPost("/account/totp/verify")]
    [AllowAnonymous]
    [EnableRateLimiting(WebPasswordSignInRateLimit.Policy)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TotpVerify(
        [FromForm] string? code,
        [FromForm] bool recovery = false,
        [FromForm] bool switchOff = false)
    {
        // Single-use: drop the pending cookie before doing anything so a replay can't reuse it.
        var pending = ReadTotpPending();
        Response.Cookies.Delete(Services.TotpPendingCookie.Name, TotpPendingCookieDeleteOptions());

        if (pending is null)
        {
            // Over the challenge's time limit: the cookie held the box's state, so the box comes back unticked.
            return TotpFailure(returnUrl: null, keepSignedIn: false);
        }

        // Nobody should type one on a screen others look at.
        if (_kioskContext.IsKiosk && (switchOff || RecoveryCodeFormat.Read(code) is not null))
        {
            return NextTotpAttempt(pending, "tablet", recovery);
        }

        // The account re-read, the lockout, the code, the replay guard and the success write live in
        // PasswordCredentialCheck, shared with the companion app's password sign-in.
        var (outcome, user) = await _credentials.CheckTotpAsync(pending.UserId, code, pending.SessionsEndedAt, switchOff);
        if (outcome == Services.TotpCheckOutcome.Passed && user is not null)
        {
            return await CompletePasswordSignInAsync(user, pending.ReturnUrl, pending.IsPersistent);
        }

        // A wrong code already counted toward the persisted, per-user lockout (the security cap); a used one, the last
        // recovery code and what cannot be a code don't.
        return outcome switch
        {
            Services.TotpCheckOutcome.WrongCode => NextTotpAttempt(pending, "1", recovery, switchOff),
            Services.TotpCheckOutcome.Replayed => NextTotpAttempt(pending, "used", recovery, switchOff),
            Services.TotpCheckOutcome.Malformed => NextTotpAttempt(pending, "form", recovery, switchOff),
            Services.TotpCheckOutcome.LastRecoveryCode => NextTotpAttempt(pending, "last", recovery: true),
            _ => TotpFailure(pending.ReturnUrl, pending.IsPersistent),
        };
    }

    // Allows a few more tries within the same window by re-issuing the cookie with the attempt counter advanced (a
    // fat-finger UX affordance only), and goes back to the challenge, which says what was wrong. Once the cap is hit the
    // bridge is gone (cookie already deleted) and the user must start from the password.
    private IActionResult NextTotpAttempt(Services.TotpPending pending, string error, bool recovery, bool switchOff = false)
    {
        var next = pending with { Attempts = pending.Attempts + 1 };
        if (next.Attempts < MaxTotpAttempts)
        {
            IssueTotpPendingCookie(next);
            var challenge = $"/account/totp?terror={error}{(recovery ? "&recovery=true" : string.Empty)}";
            if (recovery && switchOff)
            {
                // A slip must not untick the box: signing in without it would cost another code to switch off.
                challenge += "&switchOff=true";
            }

            if (!string.IsNullOrEmpty(next.ReturnUrl))
            {
                challenge += $"&returnUrl={Uri.EscapeDataString(next.ReturnUrl)}";
            }

            return Redirect(challenge);
        }

        // Over the tries with a right code: the person has to know that it needs the tick next time.
        return TotpFailure(pending.ReturnUrl, pending.IsPersistent, error == "last" ? "last" : "code");
    }

    /// <summary>
    /// Writes the signed, short-lived pending marker (<see cref="Services.TotpPending"/>) that
    /// bridges a verified password to the TOTP challenge.
    /// </summary>
    private void IssueTotpPendingCookie(Services.TotpPending pending) => Response.Cookies.Append(
        Services.TotpPendingCookie.Name,
        _totpPendingProtector.Protect(pending.Write(DateTimeOffset.UtcNow.Add(TotpPendingTtl))),
        TotpPendingCookieOptions());

    /// <summary>Reads the pending cookie: null when it is absent, tampered, malformed or expired.</summary>
    private Services.TotpPending? ReadTotpPending()
    {
        var pending = Services.TotpPendingCookie.Read(Request, _totpPendingProtector);

        // Only ever honour a local returnUrl — the same guard the password endpoint applies.
        return pending is { ReturnUrl: { } target } && !Url.IsLocalUrl(target) ? pending with { ReturnUrl = null } : pending;
    }

    // Challenge failure: back to the sign-in page, which says to start again. One answer for every cause, so a caller can
    // never tell a bad code from a lost/expired session; only the last recovery code, which the challenge has named by
    // then, has its own.
    private IActionResult TotpFailure(string? returnUrl, bool keepSignedIn, string reason = "code")
    {
        var target = $"/oauth-select?perror={reason}{(keepSignedIn ? string.Empty : "&keep=0")}";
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
