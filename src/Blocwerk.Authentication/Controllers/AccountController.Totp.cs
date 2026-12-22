using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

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
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TotpVerify([FromForm] string? code)
    {
        // Single-use: drop the pending cookie before doing anything so a replay can't reuse it.
        var hadCookie = TryReadTotpPending(out var userId, out var returnUrl, out var attempts, out var isPersistent);
        Response.Cookies.Delete(TotpPendingCookieName, TotpPendingCookieDeleteOptions());

        if (!hadCookie)
        {
            // Over the challenge's time limit: the cookie held the box's state, so the box comes back unticked.
            return TotpFailure(returnUrl: null, keepSignedIn: false);
        }

        // The account re-read, the lockout, the code, the replay guard and the success write live in
        // PasswordCredentialCheck, shared with the companion app's password sign-in.
        var (outcome, user) = await _credentials.CheckTotpAsync(userId, code);
        if (outcome == Services.TotpCheckOutcome.Passed && user is not null)
        {
            return await CompletePasswordSignInAsync(user, returnUrl, isPersistent);
        }

        if (outcome != Services.TotpCheckOutcome.WrongCode)
        {
            return TotpFailure(returnUrl, isPersistent);
        }

        // A wrong code already counted toward the persisted, per-user lockout (the security cap).
        // Then allow a few more tries within the same window by re-issuing the cookie with the attempt
        // counter advanced (a fat-finger UX affordance only), and bounce back to the challenge with a
        // generic error. Once the cap is hit the bridge is gone (cookie already deleted) and the user
        // must start from the password.
        var nextAttempt = attempts + 1;
        if (nextAttempt < MaxTotpAttempts)
        {
            IssueTotpPendingCookie(userId, returnUrl, isPersistent, nextAttempt);
            var challenge = "/account/totp?terror=1";
            if (!string.IsNullOrEmpty(returnUrl))
            {
                challenge += $"&returnUrl={Uri.EscapeDataString(returnUrl)}";
            }

            return Redirect(challenge);
        }

        return TotpFailure(returnUrl, isPersistent);
    }

    /// <summary>
    /// Writes the signed, short-lived pending marker (userId + returnUrl + expiry + attempt count) that
    /// bridges a verified password to the TOTP challenge.
    /// </summary>
    private void IssueTotpPendingCookie(Guid userId, string? returnUrl, bool isPersistent, int attempts = 0)
    {
        var expiresAt = DateTimeOffset.UtcNow.Add(TotpPendingTtl).ToUnixTimeSeconds();
        var encodedReturn = Uri.EscapeDataString(returnUrl ?? string.Empty);
        var payload = $"{userId:N}|{encodedReturn}|{expiresAt}|{attempts}|{(isPersistent ? 1 : 0)}";
        Response.Cookies.Append(TotpPendingCookieName, _totpPendingProtector.Protect(payload), TotpPendingCookieOptions());
    }

    /// <summary>
    /// Reads and validates the pending cookie. Returns false (with empty outputs) when it is absent,
    /// tampered, malformed or expired.
    /// </summary>
    private bool TryReadTotpPending(out Guid userId, out string? returnUrl, out int attempts, out bool isPersistent)
    {
        userId = Guid.Empty;
        returnUrl = null;
        attempts = 0;
        isPersistent = false;

        if (!Request.Cookies.TryGetValue(TotpPendingCookieName, out var raw) || string.IsNullOrEmpty(raw))
        {
            return false;
        }

        try
        {
            var decoded = _totpPendingProtector.Unprotect(raw);
            var parts = decoded.Split('|');
            if (parts.Length != 5
                || !Guid.TryParseExact(parts[0], "N", out var parsedUser)
                || !long.TryParse(parts[2], out var expiresAtUnix)
                || !int.TryParse(parts[3], out var parsedAttempts)
                || !int.TryParse(parts[4], out var parsedPersistent))
            {
                return false;
            }

            if (DateTimeOffset.FromUnixTimeSeconds(expiresAtUnix) < DateTimeOffset.UtcNow)
            {
                return false;
            }

            userId = parsedUser;
            var candidate = Uri.UnescapeDataString(parts[1]);

            // Only ever honour a local returnUrl — the same guard the password endpoint applies.
            returnUrl = !string.IsNullOrEmpty(candidate) && Url.IsLocalUrl(candidate) ? candidate : null;
            attempts = parsedAttempts;
            isPersistent = parsedPersistent == 1;
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    // Generic challenge failure: back to the sign-in page with the same non-specific error the password
    // path uses, so a caller can never tell a bad code from a lost/expired session.
    private IActionResult TotpFailure(string? returnUrl, bool keepSignedIn)
    {
        var target = keepSignedIn ? "/oauth-select?perror=1" : "/oauth-select?perror=1&keep=0";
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
