// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.State;

/// <summary>
/// One counter in <see cref="KioskThrottleRegistry"/>: what is being counted, how many failures it
/// tolerates in how long, and how long the first lockout lasts before the doubling starts.
/// </summary>
/// <param name="Key">Identifies the counter. Never derived from a secret.</param>
/// <param name="MaxAttempts">Failures tolerated inside <paramref name="Window"/>.</param>
/// <param name="Window">How long failures accumulate for.</param>
/// <param name="BaseLockout">The first lockout; each further consecutive burst doubles it.</param>
/// <param name="Flat">
/// True to disable the doubling, so every lockout on this scope lasts <paramref name="BaseLockout"/>.
/// For scopes whose KEY is attacker-controlled, where escalation is a denial of service rather than
/// a guessing bound, and for the slow counters.
/// </param>
/// <param name="Sliding">
/// True when each failure counts for <paramref name="Window"/> from its own time. False when the first failure opens
/// the window and the next one after its end starts a new count.
/// </param>
/// <param name="ClearedBySuccess">True when a success clears the counter; false when it only gives back its own try.</param>
public sealed record KioskThrottleScope(
    string Key,
    int MaxAttempts,
    TimeSpan Window,
    TimeSpan BaseLockout,
    bool Flat = false,
    bool Sliding = false,
    bool ClearedBySuccess = true)
{
    /// <summary>Gets how long after the last failure the counter is kept.</summary>
    public TimeSpan Memory => Window > KioskThrottleRegistry.BurstMemory ? Window : KioskThrottleRegistry.BurstMemory;
}
