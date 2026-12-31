// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>
/// How often a visitor may try to send a version: each try builds the picture, refused ones too. Held in memory only.
/// </summary>
public sealed class TrainingConfirmLimit(TimeProvider? time = null)
{
    public const int PerHour = 10;

    public const string Refusal = "You sent photos many times in the last hour. Try again later, or sign in.";

    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly ConcurrentDictionary<Guid, (DateTimeOffset From, int Count)> windows = new();

    /// <summary>Counts one try; false when the owner had <see cref="PerHour"/> within the hour already.</summary>
    public bool TryCount(Guid ownerId)
    {
        var now = clock.GetUtcNow();
        foreach (var old in windows.Where(w => now - w.Value.From >= TimeSpan.FromHours(1)).ToList())
        {
            windows.TryRemove(old);
        }

        return windows.AddOrUpdate(ownerId, _ => (now, 1), (_, w) => (w.From, w.Count + 1)).Count <= PerHour;
    }
}
