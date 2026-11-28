// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;

namespace Blocwerk.Authentication.OAuth;

/// <summary>
/// Binds one OAuth round trip to the browser that started it: the state, the provider and an optional nonce, sealed
/// with the data-protection key ring.
/// </summary>
/// <remarks>
/// <para>The state itself lives server-side and is spent by <c>/oauth-callback</c>, and the code then rides in the URL
/// of <c>/signing-in</c> and <c>/account/callback</c>. A URL like that, carried into another browser, must find no
/// cookie there: <c>/account/callback</c> completes a round trip only for a request that carries this cookie sealing
/// exactly its state, and spends it on the way.</para>
/// <para>One cookie per round trip, named after a hash of its state, so a round trip in one tab does not cancel one
/// in another. <c>SameSite=None; Secure</c>, so a provider that returns with a cross-site form POST can be checked the
/// same way; the cookie grants nothing by itself. Over https the <c>__Host-</c> prefix pins it to this host and path;
/// plain http (local development on a LAN address, where a Secure cookie is dropped) gets the same cookie without the
/// prefix. It lives as long as the server-side state does.</para>
/// </remarks>
public sealed class OAuthRoundTripCookie(IDataProtectionProvider dataProtection, TimeProvider? clock = null)
{
    /// <summary>The start of the cookie's name over https; a hash of the state follows.</summary>
    public const string SecurePrefix = "__Host-bw_oauth_";

    /// <summary>The start of the cookie's name over plain http.</summary>
    public const string PlainPrefix = "bw_oauth_";

    /// <summary>How long a round trip may take.</summary>
    public static readonly TimeSpan Ttl = TimeSpan.FromMinutes(10);

    private const string Purpose = "Blocwerk.OAuthRoundTrip.v1";

    private readonly IDataProtector protector = dataProtection.CreateProtector(Purpose);

    private TimeProvider Clock => clock ?? TimeProvider.System;

    /// <summary>Writes the cookie for a round trip to <paramref name="provider"/> under <paramref name="state"/>.</summary>
    public void Write(HttpResponse response, string state, string provider, string nonce = "")
    {
        var expires = Clock.GetUtcNow().Add(Ttl).ToUnixTimeSeconds();
        var secure = response.HttpContext.Request.IsHttps;
        response.Cookies.Append(
            NameFor(state, secure),
            protector.Protect($"{state}|{provider}|{nonce}|{expires}"),
            Options(Ttl, secure));
    }

    /// <summary>The cookie name for the round trip of <paramref name="state"/>.</summary>
    public static string NameFor(string state, bool secure)
    {
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(state)))[..16];
        return (secure ? SecurePrefix : PlainPrefix) + hash;
    }

    /// <summary>
    /// The round trip, when the request carries a sealed, unexpired cookie for exactly <paramref name="state"/>;
    /// otherwise null. Leaves the cookie in place.
    /// </summary>
    public OAuthRoundTrip? Peek(HttpRequest request, string? state) =>
        TryGetRaw(request, state, out var raw) ? Read(raw, state) : null;

    /// <summary>As <see cref="Peek"/>, and deletes the cookie, so it completes one round trip.</summary>
    public OAuthRoundTrip? Take(HttpRequest request, HttpResponse response, string? state)
    {
        if (!TryGetRaw(request, state, out var raw))
        {
            return null;
        }

        Delete(response, state!);
        return Read(raw, state);
    }

    /// <summary>Drops the cookie of <paramref name="state"/>, for a round trip that ends without completing.</summary>
    public void Delete(HttpResponse response, string state)
    {
        var secure = response.HttpContext.Request.IsHttps;
        response.Cookies.Delete(NameFor(state, secure), Options(null, secure));
    }

    private static bool TryGetRaw(HttpRequest request, string? state, out string raw)
    {
        raw = string.Empty;
        if (string.IsNullOrEmpty(state)
            || !request.Cookies.TryGetValue(NameFor(state, request.IsHttps), out var found)
            || string.IsNullOrEmpty(found))
        {
            return false;
        }

        raw = found;
        return true;
    }

    private OAuthRoundTrip? Read(string? raw, string? state)
    {
        if (string.IsNullOrEmpty(raw) || string.IsNullOrEmpty(state))
        {
            return null;
        }

        try
        {
            var parts = protector.Unprotect(raw).Split('|');
            if (parts.Length != 4
                || !long.TryParse(parts[3], out var expires)
                || DateTimeOffset.FromUnixTimeSeconds(expires) < Clock.GetUtcNow()
                || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(parts[0]), Encoding.UTF8.GetBytes(state)))
            {
                return null;
            }

            return new OAuthRoundTrip(parts[1], parts[2]);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    // SameSite=None needs Secure; over plain http the browser would drop it, so that falls back to Lax.
    private static CookieOptions Options(TimeSpan? maxAge, bool secure) => new()
    {
        HttpOnly = true,
        Secure = secure,
        SameSite = secure ? SameSiteMode.None : SameSiteMode.Lax,
        IsEssential = true,
        Path = "/",
        MaxAge = maxAge,
    };
}
