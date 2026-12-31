// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using System.Security.Cryptography;
using Blocwerk.Core.Public;

namespace Blocwerk.Core.Gyms;

/// <summary>
/// A page arrives as finished HTML and goes live a moment later, on another connection. The made-up names of the first are
/// kept here, on the server, for the second to take over, so that nobody's name changes under the reader's eyes. The page
/// only carries a random ticket for them, which works once, for the same reader and boulder.
/// </summary>
/// <param name="clock">The time, for a test.</param>
public sealed class SectionNameHandoff(TimeProvider? clock = null)
{
    /// <summary>How long a page has to go live.</summary>
    internal static readonly TimeSpan Kept = TimeSpan.FromMinutes(2);

    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, SectionNameHeld> held = new(StringComparer.Ordinal);

    internal string Keep(Guid readerId, Guid boulderId, GuestVisit visit)
    {
        var now = time.GetUtcNow();
        foreach (var (old, entry) in held)
        {
            if (entry.Until <= now)
            {
                held.TryRemove(old, out _);
            }
        }

        var ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        held[ticket] = new SectionNameHeld(readerId, boulderId, visit, now + Kept);
        return ticket;
    }

    internal GuestVisit? Take(string ticket, Guid readerId, Guid boulderId) =>
        held.TryRemove(ticket, out var entry) && entry.ReaderId == readerId && entry.BoulderId == boulderId && entry.Until > time.GetUtcNow()
            ? entry.Visit
            : null;
}
