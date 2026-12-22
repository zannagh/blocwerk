// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.State;

/// <summary>
/// Set while this very page ends its person's sessions and leaves on its own way: <see cref="BrowserSessionCircuitHandler"/>
/// finds its session over too, and a second way out would cancel the first one's page load. It counts for a few seconds
/// only: if that page load is lost, the next click leaves the usual way.
/// </summary>
/// <param name="clock">The time.</param>
public sealed class OwnSignOut(TimeProvider clock)
{
    /// <summary>How long the page may take to be gone.</summary>
    public static readonly TimeSpan Longest = TimeSpan.FromSeconds(10);

    private DateTimeOffset? until;

    /// <summary>Gets a value indicating whether the page is leaving by itself.</summary>
    public bool UnderWay => until > clock.GetUtcNow();

    /// <summary>The page is about to end the sessions, or to leave.</summary>
    public void Begin() => until = clock.GetUtcNow() + Longest;

    /// <summary>Nothing was ended, and the page stays.</summary>
    public void GiveUp() => until = null;
}
