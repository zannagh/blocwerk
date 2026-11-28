// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;

namespace Blocwerk.Authentication.Apple;

/// <summary>
/// Carries a web Sign in with Apple that waits for confirmation (the account and the Apple ID, sealed with the
/// data-protection key ring) to the next sign-in in the same browser, which confirms the link when it signs in to that
/// account with another method.
/// </summary>
/// <remarks>
/// Written only by a verified Apple round trip that ended in this browser. It confirms nothing by itself: the password,
/// TOTP or provider sign-in that follows must open the same account. It lives fifteen minutes and is spent by that
/// sign-in either way.
/// </remarks>
public sealed class AppleConfirmCookie(IDataProtectionProvider dataProtection, TimeProvider? clock = null)
{
    /// <summary>The cookie's name.</summary>
    public const string Name = "__Host-bw_apple_confirm";

    /// <summary>How long the confirmation may take.</summary>
    public static readonly TimeSpan Ttl = TimeSpan.FromMinutes(15);

    private const string Purpose = "Blocwerk.AppleConfirm.v1";

    private readonly IDataProtector protector = dataProtection.CreateProtector(Purpose);

    private TimeProvider Clock => clock ?? TimeProvider.System;

    /// <summary>Writes the cookie for <paramref name="userId"/> and <paramref name="subject"/>.</summary>
    public void Write(HttpResponse response, Guid userId, string subject)
    {
        var expires = Clock.GetUtcNow().Add(Ttl).ToUnixTimeSeconds();
        response.Cookies.Append(Name, protector.Protect($"{userId:N}|{expires}|{subject}"), Options(Ttl));
    }

    /// <summary>True when the request carries the cookie; reads nothing and costs nothing.</summary>
    public static bool IsPresent(HttpRequest request) => request.Cookies.ContainsKey(Name);

    /// <summary>
    /// The pending account and Apple ID when the request carries a sealed, unexpired cookie; otherwise null. Deletes the
    /// cookie either way.
    /// </summary>
    public (Guid UserId, string Subject)? Take(HttpRequest request, HttpResponse response)
    {
        if (!request.Cookies.TryGetValue(Name, out var raw) || string.IsNullOrEmpty(raw))
        {
            return null;
        }

        response.Cookies.Delete(Name, Options(null));
        try
        {
            var parts = protector.Unprotect(raw).Split('|', 3);
            if (parts.Length != 3
                || !Guid.TryParseExact(parts[0], "N", out var userId)
                || !long.TryParse(parts[1], out var expires)
                || DateTimeOffset.FromUnixTimeSeconds(expires) < Clock.GetUtcNow()
                || string.IsNullOrEmpty(parts[2]))
            {
                return null;
            }

            return (userId, parts[2]);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    private static CookieOptions Options(TimeSpan? maxAge) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Lax,
        IsEssential = true,
        Path = "/",
        MaxAge = maxAge,
    };
}
