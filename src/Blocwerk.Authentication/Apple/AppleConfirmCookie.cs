// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;

namespace Blocwerk.Authentication.Apple;

/// <summary>
/// Carries a web Sign in with Apple that waits for its owner's decision (the account, the Apple ID, and whether a
/// sign-in to that account has followed, sealed with the data-protection key ring) through the next sign-in in the same
/// browser to the confirmation page.
/// </summary>
/// <remarks>
/// Written only by a verified Apple round trip that ended in this browser. It decides nothing by itself: the password,
/// TOTP or provider sign-in that follows must open the same account to mark it signed in, and then the owner confirms
/// or removes the link on the page. It lives fifteen minutes. Over https it is <c>__Host-</c> and Secure; plain http
/// (local development) gets the same cookie without them, as the OAuth round-trip cookie does.
/// </remarks>
public sealed class AppleConfirmCookie(IDataProtectionProvider dataProtection, TimeProvider? clock = null)
{
    /// <summary>The cookie's name over https.</summary>
    public const string SecureName = "__Host-bw_apple_confirm";

    /// <summary>The cookie's name over plain http (local development), where a Secure cookie is dropped.</summary>
    public const string PlainName = "bw_apple_confirm";

    /// <summary>How long the decision may take.</summary>
    public static readonly TimeSpan Ttl = TimeSpan.FromMinutes(15);

    private const string Purpose = "Blocwerk.AppleConfirm.v2";

    private readonly IDataProtector protector = dataProtection.CreateProtector(Purpose);

    private TimeProvider Clock => clock ?? TimeProvider.System;

    /// <summary>Writes the cookie for <paramref name="pending"/>, valid for <see cref="Ttl"/> from now.</summary>
    public void Write(HttpResponse response, AppleConfirmPending pending)
    {
        var expires = Clock.GetUtcNow().Add(Ttl).ToUnixTimeSeconds();
        var payload = $"{pending.UserId:N}|{expires}|{(pending.SignedIn ? 1 : 0)}|{pending.Subject}";
        var secure = response.HttpContext.Request.IsHttps;
        response.Cookies.Append(NameFor(secure), protector.Protect(payload), Options(Ttl, secure));
    }

    /// <summary>True when the request carries the cookie; reads nothing and costs nothing.</summary>
    public static bool IsPresent(HttpRequest request) => request.Cookies.ContainsKey(NameFor(request.IsHttps));

    /// <summary>The cookie's name for a request over https or plain http.</summary>
    public static string NameFor(bool secure) => secure ? SecureName : PlainName;

    /// <summary>The pending decision when the request carries a sealed, unexpired cookie; otherwise null.</summary>
    public AppleConfirmPending? Peek(HttpRequest request) =>
        request.Cookies.TryGetValue(NameFor(request.IsHttps), out var raw) ? Read(raw) : null;

    /// <summary>As <see cref="Peek"/>, and deletes the cookie either way.</summary>
    public AppleConfirmPending? Take(HttpRequest request, HttpResponse response)
    {
        var secure = request.IsHttps;
        if (!request.Cookies.TryGetValue(NameFor(secure), out var raw) || string.IsNullOrEmpty(raw))
        {
            return null;
        }

        response.Cookies.Delete(NameFor(secure), Options(null, secure));
        return Read(raw);
    }

    private AppleConfirmPending? Read(string? raw)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return null;
        }

        try
        {
            var parts = protector.Unprotect(raw).Split('|', 4);
            if (parts.Length != 4
                || !Guid.TryParseExact(parts[0], "N", out var userId)
                || !long.TryParse(parts[1], out var expires)
                || DateTimeOffset.FromUnixTimeSeconds(expires) < Clock.GetUtcNow()
                || parts[2] is not ("0" or "1")
                || string.IsNullOrEmpty(parts[3]))
            {
                return null;
            }

            return new AppleConfirmPending(userId, parts[3], parts[2] == "1");
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    private static CookieOptions Options(TimeSpan? maxAge, bool secure) => new()
    {
        HttpOnly = true,
        Secure = secure,
        SameSite = SameSiteMode.Lax,
        IsEssential = true,
        Path = "/",
        MaxAge = maxAge,
    };
}
