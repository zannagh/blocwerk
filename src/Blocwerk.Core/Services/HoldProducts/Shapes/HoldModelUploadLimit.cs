// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>Each account's uploads within the hour, in memory, as Wall Training counts its confirms.</summary>
internal sealed class HoldModelUploadLimit
{
    private readonly ConcurrentDictionary<Guid, (DateTimeOffset From, long Count)> windows = new();

    /// <summary>Counts one upload; false when the account had <paramref name="perHour"/> within the hour already.</summary>
    public bool TryCount(Guid userId, long perHour)
    {
        var now = DateTimeOffset.UtcNow;
        return windows.AddOrUpdate(
            userId,
            _ => (now, 1),
            (_, w) => now - w.From >= TimeSpan.FromHours(1) ? (now, 1) : (w.From, w.Count + 1)).Count <= perHour;
    }
}
