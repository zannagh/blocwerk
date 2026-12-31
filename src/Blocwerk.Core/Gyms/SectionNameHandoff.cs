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

    /// <summary>How many pages may wait at once: past it the oldest goes, and its live page draws other names.</summary>
    internal const int Most = 2000;

    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, SectionNameHeld> held = new(StringComparer.Ordinal);

    internal string Keep(Guid readerId, Guid boulderId, GuestVisit visit)
    {
        var now = time.GetUtcNow();
        while (held.Count >= Most)
        {
            held.TryRemove(held.MinBy(e => e.Value.Until).Key, out _);
        }

        var ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        held[ticket] = new SectionNameHeld(readerId, boulderId, visit, now + Kept);
        _ = ForgetAsync(ticket);
        return ticket;
    }

    /// <summary>Gets how many pages wait.</summary>
    internal int Waiting => held.Count;

    // A page that never goes live leaves nothing behind, whether or not another one comes.
    private async Task ForgetAsync(string ticket)
    {
        await Task.Delay(Kept, time);
        held.TryRemove(ticket, out _);
    }

    internal GuestVisit? Take(string ticket, Guid readerId, Guid boulderId) =>
        held.TryRemove(ticket, out var entry) && entry.ReaderId == readerId && entry.BoulderId == boulderId && entry.Until > time.GetUtcNow()
            ? entry.Visit
            : null;
}
