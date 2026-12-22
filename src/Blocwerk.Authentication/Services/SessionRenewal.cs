// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using System.Security.Claims;
using System.Security.Cryptography;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Http;

namespace Blocwerk.Authentication.Services;

/// <summary>
/// Lets the one browser that set a new password stay signed in, although that ended every session. An open page cannot
/// write a cookie, so it loads <see cref="Path"/> with a ticket, and that request gets a new cookie for the old one.
/// </summary>
/// <remarks>
/// A ticket works once, for a minute, on that path only, and only together with the cookie of the very session it was
/// made for: alone it signs nobody in. It names the ending it makes up for, so a later one still counts.
/// </remarks>
/// <param name="states">When the account's sessions ended last.</param>
/// <param name="clock">The time.</param>
public sealed class SessionRenewal(IAccountSessionStates states, TimeProvider clock)
{
    /// <summary>The path that renews the session.</summary>
    public const string Path = "/account/renew-session";

    /// <summary>How long a ticket stays good.</summary>
    public static readonly TimeSpan Ttl = TimeSpan.FromMinutes(1);

    private static readonly object ItemKey = new();

    private readonly ConcurrentDictionary<string, Ticket> tickets = new(StringComparer.Ordinal);

    /// <summary>Whether this request spent a ticket, so its session is to be renewed.</summary>
    /// <param name="http">The request.</param>
    /// <returns>True when it did.</returns>
    public static bool IsDue(HttpContext http) => http.Items.ContainsKey(ItemKey);

    /// <summary>The path that renews <paramref name="principal"/>'s session.</summary>
    /// <param name="principal">The session that ended the others.</param>
    /// <param name="userId">Its account.</param>
    /// <param name="ended">The moment it ended them.</param>
    /// <returns>The path with a new ticket.</returns>
    public string PathFor(ClaimsPrincipal principal, Guid userId, DateTimeOffset ended)
    {
        var now = clock.GetUtcNow();
        foreach (var (old, kept) in tickets)
        {
            if (kept.Until <= now)
            {
                tickets.TryRemove(old, out _);
            }
        }

        var ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        tickets[ticket] = new Ticket(userId, SessionOf(principal), ended, now + Ttl);
        return $"{Path}?ticket={ticket}";
    }

    /// <summary>Spends the ticket of a request whose session has ended.</summary>
    /// <param name="http">The request.</param>
    /// <param name="principal">Its session.</param>
    /// <returns>True when the session may go on, for this request.</returns>
    public async Task<bool> TrySpendAsync(HttpContext http, ClaimsPrincipal principal)
    {
        if (!http.Request.Path.Equals(Path, StringComparison.OrdinalIgnoreCase)
            || !tickets.TryRemove(http.Request.Query["ticket"].ToString(), out var ticket)
            || ticket.Until <= clock.GetUtcNow()
            || ticket.Session != SessionOf(principal)
            || await states.OfAsync(ticket.UserId) is not { MaySignIn: true } state
            || state.SessionsEndedAt != ticket.Ended)
        {
            return false;
        }

        http.Items[ItemKey] = true;
        return true;
    }

    // Two browsers of one person differ in when they began.
    private static string SessionOf(ClaimsPrincipal principal) =>
        $"{principal.FindFirst("uid")?.Value}|{ReadOnlyCaller.IdentityKey(principal)}|{principal.FindFirst(BrowserSessionStart.ClaimType)?.Value}";

    private sealed record Ticket(Guid UserId, string Session, DateTimeOffset Ended, DateTimeOffset Until);
}
