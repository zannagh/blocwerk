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
/// <para>
/// Until the new cookie is there, any other request of that browser still carries the old one and is refused, and the
/// answer to a refusal deletes the cookie: the renewal would find none. So the page announces its session first
/// (<see cref="Announce"/>), and for that minute such an answer leaves the cookie alone (<see cref="Awaits"/>).
/// </para>
/// All of this is in memory: after a restart the browser signs in again.
/// </remarks>
/// <param name="states">When the account's sessions ended last.</param>
/// <param name="clock">The time.</param>
public sealed class SessionRenewal(IAccountSessionStates states, TimeProvider clock)
{
    /// <summary>The path that renews the session.</summary>
    public const string Path = "/account/renew-session";

    /// <summary>How long a ticket and an announcement stay good.</summary>
    public static readonly TimeSpan Ttl = TimeSpan.FromMinutes(1);

    private static readonly object SpentKey = new();
    private static readonly object AwaitedKey = new();

    private readonly ConcurrentDictionary<string, Ticket> tickets = new(StringComparer.Ordinal);
    private readonly RenewalNotices notices = new(clock);

    /// <summary>Whether this request spent a ticket, so its session is to be renewed.</summary>
    /// <param name="http">The request.</param>
    /// <returns>True when it did.</returns>
    public static bool IsDue(HttpContext http) => http.Items.ContainsKey(SpentKey);

    /// <summary>The announced session this request came with. It was refused: this is not who is signed in.</summary>
    /// <param name="http">The request.</param>
    /// <returns>The session, or null.</returns>
    public static ClaimsPrincipal? AwaitedOf(HttpContext http) => http.Items[AwaitedKey] as ClaimsPrincipal;

    /// <summary>To be called before the sessions end: <paramref name="principal"/>'s is about to be renewed.</summary>
    /// <param name="principal">The session that ends the others.</param>
    /// <returns>What <see cref="Withdraw"/> needs to take this very announcement back.</returns>
    public Guid Announce(ClaimsPrincipal principal) => notices.Announce(SessionOf(principal), Ttl);

    /// <summary>
    /// This caller ended nothing, so it renews nothing. Another tab of the same browser may have: its announcement stays,
    /// and so does the one of a ticket (<see cref="PathFor"/>).
    /// </summary>
    /// <param name="principal">The announced session.</param>
    /// <param name="by">What <see cref="Announce"/> gave.</param>
    public void Withdraw(ClaimsPrincipal principal, Guid by) => notices.Withdraw(SessionOf(principal), by);

    /// <summary>Whether the refused session of a request is an announced one, so that its cookie has to stay. It lets nobody in.</summary>
    /// <param name="http">The request.</param>
    /// <param name="principal">Its session.</param>
    /// <returns>True when the answer must not delete the cookie.</returns>
    public bool Awaits(HttpContext http, ClaimsPrincipal principal)
    {
        if (!notices.IsAwaited(SessionOf(principal)))
        {
            return false;
        }

        http.Items[AwaitedKey] = principal;
        return true;
    }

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

        // From here on it is the ticket's minute, and nobody takes that back.
        Announce(principal);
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
        var session = SessionOf(principal);
        if (!http.Request.Path.Equals(Path, StringComparison.OrdinalIgnoreCase)
            || !tickets.TryRemove(http.Request.Query["ticket"].ToString(), out var ticket)
            || ticket.Until <= clock.GetUtcNow()
            || ticket.Session != session
            || !notices.IsAwaited(session)
            || await states.OfAsync(ticket.UserId) is not { MaySignIn: true } state
            || state.SessionsEndedAt != ticket.Ended)
        {
            return false;
        }

        http.Items[SpentKey] = session;
        return true;
    }

    /// <summary>To be called once the new cookie is written: links the new session to the old one.</summary>
    /// <param name="http">The request that spent the ticket.</param>
    /// <param name="renewed">The new session.</param>
    /// <returns>False when the person signed out meanwhile: the new session must not live.</returns>
    public bool Complete(HttpContext http, ClaimsPrincipal renewed) =>
        http.Items[SpentKey] is string old && notices.Complete(old, SessionOf(renewed));

    /// <summary>
    /// The person signs out in this browser: a renewal still under way comes to nothing, and one that is done already
    /// ends with it. Its cookie may still be on the way here, so deleting cookies alone would not do.
    /// </summary>
    /// <param name="http">The request that signs out.</param>
    public void SignOut(HttpContext http)
    {
        if ((AwaitedOf(http) ?? http.User) is { Identity.IsAuthenticated: true } session)
        {
            notices.SignOut(SessionOf(session));
        }
    }

    /// <summary>Whether <paramref name="principal"/>'s session came from a renewal the person signed out of.</summary>
    /// <param name="principal">A session that otherwise counts.</param>
    /// <returns>True when it is over.</returns>
    public bool WasSignedOut(ClaimsPrincipal principal) => notices.WasSignedOut(() => SessionOf(principal));

    // Two browsers of one person differ in when they began.
    private static string SessionOf(ClaimsPrincipal principal) =>
        $"{principal.FindFirst("uid")?.Value}|{ReadOnlyCaller.IdentityKey(principal)}|{principal.FindFirst(BrowserSessionStart.ClaimType)?.Value}";

    private sealed record Ticket(Guid UserId, string Session, DateTimeOffset Ended, DateTimeOffset Until);
}
