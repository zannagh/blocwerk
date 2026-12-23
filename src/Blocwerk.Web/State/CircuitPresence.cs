// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.State;

/// <summary>
/// Whether the circuit's browser is there. A phone that was locked or a tab that went away without a goodbye leaves its
/// circuit behind for <see cref="EditActivityPolicy.DisconnectedCircuitRetention"/>. Scoped, set by
/// <see cref="CircuitPresenceHandler"/>; a prerender and a new circuit count as there.
/// </summary>
public sealed class CircuitPresence
{
    private int away;

    /// <summary>Raised after the browser went (true) or came back (false).</summary>
    public event Action<bool>? Changed;

    public bool IsAway => Volatile.Read(ref away) == 1;

    public void Set(bool isAway)
    {
        if (Interlocked.Exchange(ref away, isAway ? 1 : 0) != (isAway ? 1 : 0))
        {
            Changed?.Invoke(isAway);
        }
    }
}
