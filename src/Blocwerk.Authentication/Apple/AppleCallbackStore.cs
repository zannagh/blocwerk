// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

namespace Blocwerk.Authentication.Apple;

/// <summary>
/// Holds an Apple authorization code's <see cref="AppleCallbackTicket"/> from the form POST until
/// <c>/account/callback</c> spends it. A code is only ever added for a state this server issued for Apple; whether the
/// code belongs to the browser completing the round trip is decided there, by its round-trip cookie and nonce.
/// </summary>
/// <remarks>A singleton, in memory, like the state store the other providers use; Apple's codes live five minutes.</remarks>
public sealed class AppleCallbackStore(TimeProvider? clock = null)
{
    /// <summary>How long a ticket waits for its callback.</summary>
    public static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);

    private const int MaxCodeLength = 512;

    private readonly ConcurrentDictionary<string, AppleCallbackTicket> tickets = new(StringComparer.Ordinal);

    private TimeProvider Clock => clock ?? TimeProvider.System;

    /// <summary>Keeps a ticket for <paramref name="code"/>; false for an unusable or already known code.</summary>
    public bool Add(string code, string state, string? name)
    {
        if (string.IsNullOrEmpty(code) || code.Length > MaxCodeLength)
        {
            return false;
        }

        Sweep();
        return tickets.TryAdd(code, new AppleCallbackTicket(state, name, Clock.GetUtcNow().Add(Ttl)));
    }

    /// <summary>
    /// Removes and returns the live ticket Apple's callback parked for <paramref name="code"/> under
    /// <paramref name="state"/>. A request naming another state finds nothing and leaves the ticket in place.
    /// </summary>
    public bool TryTake(string? code, string? state, [NotNullWhen(true)] out AppleCallbackTicket? ticket)
    {
        ticket = null;
        if (string.IsNullOrEmpty(code)
            || !tickets.TryGetValue(code, out var found)
            || !string.Equals(found.State, state, StringComparison.Ordinal)
            || !tickets.TryRemove(new KeyValuePair<string, AppleCallbackTicket>(code, found)))
        {
            return false;
        }

        if (found.ExpiresAt < Clock.GetUtcNow())
        {
            return false;
        }

        ticket = found;
        return true;
    }

    private void Sweep()
    {
        var now = Clock.GetUtcNow();
        foreach (var entry in tickets)
        {
            if (entry.Value.ExpiresAt < now)
            {
                tickets.TryRemove(entry.Key, out _);
            }
        }
    }
}
