// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Authentication.Services;

/// <summary>
/// What <see cref="SessionRenewal"/> remembers about sessions on their way to a new cookie, by the session's key. An entry
/// runs out by time and not with the renewal: a late answer would otherwise delete the new cookie.
/// </summary>
/// <param name="clock">The time.</param>
internal sealed class RenewalNotices(TimeProvider clock)
{
    /// <summary>
    /// How long a renewed session that was signed out at once stays refused. Its cookie, if it still arrives, comes with the
    /// next page, and that page's first request deletes it.
    /// </summary>
    internal static readonly TimeSpan RefusedFor = TimeSpan.FromDays(1);

    private readonly Lock gate = new();
    private readonly Dictionary<string, RenewalNotice> announced = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeOffset> refused = new(StringComparer.Ordinal);
    private volatile bool anyRefused;

    /// <summary>Notes the session, or gives its note more time; a sign-out noted meanwhile stays.</summary>
    /// <param name="session">The session.</param>
    /// <param name="time">For how long.</param>
    /// <returns>What takes this very announcement back.</returns>
    public Guid Announce(string session, TimeSpan time)
    {
        lock (gate)
        {
            var now = clock.GetUtcNow();
            foreach (var old in announced.Where(n => n.Value.Until <= now).Select(n => n.Key).ToList())
            {
                announced.Remove(old);
            }

            var noted = announced.GetValueOrDefault(session) ?? new RenewalNotice([], now, null, false);
            var by = Guid.NewGuid();
            announced[session] = noted with { By = noted.By.Add(by), Until = now + time };
            return by;
        }
    }

    /// <summary>Takes one announcement back. The session is forgotten with the last one, but not a sign-out.</summary>
    /// <param name="session">The session.</param>
    /// <param name="by">What <see cref="Announce"/> gave.</param>
    public void Withdraw(string session, Guid by)
    {
        lock (gate)
        {
            if (!announced.TryGetValue(session, out var notice))
            {
                return;
            }

            var left = notice.By.Remove(by);
            if (left.IsEmpty && !notice.SignedOut)
            {
                announced.Remove(session);
                return;
            }

            announced[session] = notice with { By = left };
        }
    }

    /// <summary>Whether the session is noted, still in time, and not signed out.</summary>
    /// <param name="session">The session.</param>
    /// <returns>True when it is.</returns>
    public bool IsAwaited(string session)
    {
        lock (gate)
        {
            return announced.TryGetValue(session, out var notice) && !notice.SignedOut && notice.Until > clock.GetUtcNow();
        }
    }

    /// <summary>Notes which session the old one became.</summary>
    /// <param name="session">The old session.</param>
    /// <param name="renewed">The new one.</param>
    /// <returns>False when the person signed out meanwhile, or the note is gone.</returns>
    public bool Complete(string session, string renewed)
    {
        lock (gate)
        {
            if (!announced.TryGetValue(session, out var notice) || notice.SignedOut)
            {
                return false;
            }

            announced[session] = notice with { RenewedAs = renewed };
            return true;
        }
    }

    /// <summary>The person signed out with the old session: it is no longer awaited, and what it became is refused.</summary>
    /// <param name="session">The old session.</param>
    public void SignOut(string session)
    {
        lock (gate)
        {
            if (!announced.TryGetValue(session, out var notice))
            {
                return;
            }

            announced[session] = notice with { SignedOut = true };
            if (notice.RenewedAs is { } renewed)
            {
                refused[renewed] = clock.GetUtcNow() + RefusedFor;
                anyRefused = true;
            }
        }
    }

    /// <summary>Whether the session came from a renewal that was signed out. Asked on every request, so it is cheap while there is none.</summary>
    /// <param name="session">Gives the session.</param>
    /// <returns>True when it did.</returns>
    public bool WasSignedOut(Func<string> session)
    {
        if (!anyRefused)
        {
            return false;
        }

        var asked = session();
        lock (gate)
        {
            var now = clock.GetUtcNow();
            foreach (var old in refused.Where(r => r.Value <= now).Select(r => r.Key).ToList())
            {
                refused.Remove(old);
            }

            anyRefused = refused.Count > 0;
            return refused.ContainsKey(asked);
        }
    }
}
