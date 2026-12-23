// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.State;

/// <summary>One counted try, from <see cref="KioskThrottleRegistry.TryBegin"/> until its outcome is known.</summary>
/// <param name="scopes">The counters it counts in.</param>
public sealed class KioskThrottleAttempt(IReadOnlyList<KioskThrottleScope> scopes)
{
    /// <summary>Gets the counters it counts in.</summary>
    internal IReadOnlyList<KioskThrottleScope> Scopes { get; } = scopes;
}
