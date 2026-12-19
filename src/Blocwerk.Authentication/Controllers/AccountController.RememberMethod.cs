using Microsoft.AspNetCore.Http;

namespace Blocwerk.Authentication.Controllers;

/// <summary>
/// Login-UX cookie wiring: the "returning visitor" marker that lets the landing page skip Get Started,
/// and the per-provider usage counter that auto-enables remember-my-method after repeated sign-ins.
/// </summary>
public partial class AccountController
{
    // Compact per-provider sign-in counter (e.g. "github:2|google:1"). Once a provider reaches the
    // auto-remember threshold we set RememberedMethodCookie for the user automatically.
    private const string MethodCountsCookie = "bw_method_counts";

    // Reaching this many sign-ins with one provider auto-enables remember-my-method for it.
    private const int AutoRememberThreshold = 3;

    /// <summary>
    /// Marks this device as a returning visitor so the Get Started landing is skipped on the next
    /// logged-out visit to "/". Set on every successful sign-in path; the cookie itself is owned by
    /// <see cref="Services.UserCookieSignIn"/>, which the non-OAuth sign-ins call directly.
    /// </summary>
    private void SetReturningVisitorCookie()
    {
        Services.UserCookieSignIn.AppendReturningVisitorCookie(HttpContext);
    }

    /// <summary>
    /// Records one more successful OAuth sign-in with <paramref name="provider"/> and, once that
    /// provider crosses <see cref="AutoRememberThreshold"/>, auto-enables remember-my-method for it —
    /// unless the user explicitly opted out on THIS login (the count still advances either way).
    /// </summary>
    private void TrackProviderUsageAndMaybeRemember(string provider, bool persistent)
    {
        if (string.IsNullOrEmpty(provider))
        {
            return;
        }

        var counts = MethodUsageCounts.Parse(Request.Cookies[MethodCountsCookie]);
        var used = MethodUsageCounts.Increment(counts, provider);
        Response.Cookies.Append(MethodCountsCookie, MethodUsageCounts.Serialize(counts), MethodCountsCookieOptions());

        if (persistent && used >= AutoRememberThreshold)
        {
            Response.Cookies.Append(RememberedMethodCookie, provider, RememberedMethodCookieOptions());
        }
    }

    private CookieOptions MethodCountsCookieOptions() => new()
    {
        HttpOnly = true,
        Secure = Request.IsHttps,
        SameSite = SameSiteMode.Lax,
        IsEssential = true,
        MaxAge = TimeSpan.FromDays(365),
        Path = "/",
    };
}
