// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Blocwerk.Core.Helpers;
using Microsoft.AspNetCore.DataProtection;

namespace Blocwerk.Authentication.Services;

/// <summary>
/// A short-lived pass for <c>GET /account/logout</c>, for the sign-outs the server starts itself (a kiosk session
/// ending, an account just deleted), which can only navigate, not submit a form.
/// </summary>
/// <remarks>
/// Sign-out is otherwise a POST with an antiforgery token, so a third-party page cannot sign somebody out with a
/// top-level navigation. A ticket is sealed with the data-protection key ring, names the account it was issued to,
/// and lives two minutes: one minted for somebody else's account counts for nothing here. It is not single-use, and it
/// would sign out any of the same account's sessions that presented it; only the server ever mints one.
/// </remarks>
public sealed class LogoutTicket(IDataProtectionProvider dataProtection, TimeProvider? clock = null)
{
    /// <summary>The query parameter that carries a ticket.</summary>
    public const string QueryParameter = "ticket";

    /// <summary>How long a ticket stays good.</summary>
    public static readonly TimeSpan Ttl = TimeSpan.FromMinutes(2);

    private const string Purpose = "Blocwerk.Logout.v1";

    private readonly IDataProtector protector = dataProtection.CreateProtector(Purpose);

    private TimeProvider Clock => clock ?? TimeProvider.System;

    /// <summary>The path that signs <paramref name="principal"/>'s session out without a form.</summary>
    public string LogoutPathFor(ClaimsPrincipal principal) =>
        $"/account/logout?{QueryParameter}={Uri.EscapeDataString(Issue(principal))}";

    /// <summary>A ticket for <paramref name="principal"/>'s session.</summary>
    public string Issue(ClaimsPrincipal principal)
    {
        var expires = Clock.GetUtcNow().Add(Ttl).ToUnixTimeSeconds();
        return protector.Protect($"{SessionOf(principal)}|{expires}");
    }

    /// <summary>Whether <paramref name="ticket"/> was issued to <paramref name="principal"/>'s account and is live.</summary>
    public bool IsValidFor(ClaimsPrincipal principal, string? ticket)
    {
        var session = SessionOf(principal);
        if (string.IsNullOrEmpty(ticket) || string.IsNullOrEmpty(session))
        {
            return false;
        }

        try
        {
            var decoded = protector.Unprotect(ticket);
            var cut = decoded.LastIndexOf('|');
            return cut > 0
                && long.TryParse(decoded[(cut + 1)..], out var expires)
                && DateTimeOffset.FromUnixTimeSeconds(expires) >= Clock.GetUtcNow()
                && CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(decoded[..cut]),
                    Encoding.UTF8.GetBytes(session));
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    // The account the session acts as: the exact user id a password or kiosk sign-in stamps, else the OAuth identifier;
    // empty when the principal names neither, which no ticket matches.
    private static string SessionOf(ClaimsPrincipal principal)
    {
        if (principal.Identity is not ClaimsIdentity { IsAuthenticated: true } identity)
        {
            return string.Empty;
        }

        if (identity.FindFirst("uid")?.Value is { Length: > 0 } uid)
        {
            return $"uid:{uid}";
        }

        var identifier = identity.ToUserIdentifier();
        return string.IsNullOrEmpty(identifier) ? string.Empty : $"id:{identifier}";
    }
}
