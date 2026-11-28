using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Blocwerk.Authentication.Resources;

namespace Blocwerk.Authentication.Providers;

/// <summary>
/// The server-side half of an OAuth state: which provider a round trip went to and where it returns. Each state is
/// single-use (spent by <c>/oauth-callback</c>) and expires on its own after <see cref="Ttl"/>.
/// </summary>
public class RedirectUriProvider(TimeProvider? clock = null)
{
    /// <summary>How long a state waits for the provider to send the browser back.</summary>
    public static readonly TimeSpan Ttl = TimeSpan.FromMinutes(10);

    private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<string, (RedirectSettings Settings, DateTimeOffset ExpiresAt)> states =
        new(StringComparer.Ordinal);

    private long nextSweepTicks;

    private TimeProvider Clock => clock ?? TimeProvider.System;

    public void AddRedirectUri(string state, RedirectSettings redirectSettings)
    {
        Sweep();
        states.TryAdd(state, (redirectSettings, Clock.GetUtcNow().Add(Ttl)));
    }

    /// <summary>Spends <paramref name="state"/>: true, once, while it is unexpired.</summary>
    public bool GetRedirectUri(string state, [MaybeNullWhen(false)] out RedirectSettings redirectSettings)
    {
        redirectSettings = default;
        if (!states.TryRemove(state, out var entry) || entry.ExpiresAt < Clock.GetUtcNow())
        {
            return false;
        }

        redirectSettings = entry.Settings;
        return true;
    }

    // At most once a minute, so starting a round trip stays cheap however many are pending.
    private void Sweep()
    {
        var now = Clock.GetUtcNow();
        var due = Interlocked.Read(ref nextSweepTicks);
        if (now.UtcTicks < due
            || Interlocked.CompareExchange(ref nextSweepTicks, now.Add(SweepInterval).UtcTicks, due) != due)
        {
            return;
        }

        foreach (var entry in states)
        {
            if (entry.Value.ExpiresAt < now)
            {
                states.TryRemove(entry.Key, out _);
            }
        }
    }
}
