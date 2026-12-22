// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Threading.RateLimiting;
using Blocwerk.Authentication.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Authentication.Endpoints;

/// <summary>
/// The per-address limit of the web's password form (<c>/account/password</c>) and the code after it
/// (<c>/account/totp/verify</c>), counted together. A climbing hall is one address, so it
/// leaves room for a whole group signing in at once; it stops a script that goes through many names. An IPv6 caller
/// counts per /64 (<see cref="FeedAddress"/>). A refused attempt never reaches the password check, so it counts against
/// no account: the lockout stays the cap per account.
/// </summary>
public static class WebPasswordSignInRateLimit
{
    public const string Policy = "web-password-signin";

    /// <summary>Where a refused attempt lands: the sign-in page, which says what to do.</summary>
    public const string RefusedPath = "/oauth-select?perror=limit";

    /// <summary>Attempts one client address may make per <see cref="Window"/>, successes included.</summary>
    public const int AttemptsPerWindow = 30;

    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    // The authenticator's step: its form has only the code, the rest waits in the cookie.
    private const string TotpPath = "/account/totp/verify";

    // The form is a name, a password and a return address; anything longer is not read to refuse it.
    private const int LargestFormRead = 16 * 1024;

    public static IServiceCollection AddWebPasswordSignInLimit(this IServiceCollection services) =>
        services.AddRateLimitPolicy(
            Policy,
            http => RateLimitPartition.GetFixedWindowLimiter(
                FeedAddress.PartitionOf(http.Connection.RemoteIpAddress),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = AttemptsPerWindow,
                    Window = Window,
                    QueueLimit = 0,
                    AutoReplenishment = true,
                }),
            async (context, ct) =>
            {
                var http = context.HttpContext;
                http.RequestServices.GetRequiredService<ILoggerFactory>()
                    .CreateLogger(typeof(WebPasswordSignInRateLimit))
                    .LogWarning("Web password sign-in rate limit hit from {RemoteIp}", http.Connection.RemoteIpAddress);

                // A person's browser shows whatever answers its form, so the answer is the sign-in page, not a bare 429.
                http.Response.Headers.CacheControl = "no-store";
                http.Response.Redirect(await RefusedTargetAsync(http, ct));
            });

    /// <summary>The sign-in page with where to go and the choice to stay signed in, as after a wrong password or code.</summary>
    private static async Task<string> RefusedTargetAsync(HttpContext http, CancellationToken ct)
    {
        if (http.Request.Path == TotpPath)
        {
            var protection = http.RequestServices.GetRequiredService<IDataProtectionProvider>();
            var pending = TotpPendingCookie.Read(http.Request, protection.CreateProtector(TotpPendingCookie.Purpose));
            return Target(http, pending?.IsPersistent == true, pending?.ReturnUrl);
        }

        if (!http.Request.HasFormContentType || http.Request.ContentLength is not <= LargestFormRead)
        {
            return RefusedPath;
        }

        try
        {
            var form = await http.Request.ReadFormAsync(ct);
            return Target(http, form["keepSignedIn"] == "true", form["returnUrl"].ToString());
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            return RefusedPath;
        }
    }

    private static string Target(HttpContext http, bool keepSignedIn, string? returnUrl)
    {
        var target = keepSignedIn ? RefusedPath : RefusedPath + "&keep=0";
        return LocalReturnUrl.IsLocal(http, returnUrl) ? $"{target}&returnUrl={Uri.EscapeDataString(returnUrl!)}" : target;
    }
}
