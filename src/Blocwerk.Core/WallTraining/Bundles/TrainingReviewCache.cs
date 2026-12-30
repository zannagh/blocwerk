// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>
/// What the review page reads out of a frozen version, kept so that a version's zip is opened once: a confirmed version
/// never changes. Bounded, and nothing stays longer than <see cref="Kept"/>, so a withdrawn photo does not linger.
/// </summary>
public sealed class TrainingReviewCache(TimeProvider? time = null, int capacity = TrainingReviewCache.Capacity)
{
    public const int Capacity = 600;
    public static readonly TimeSpan Kept = TimeSpan.FromMinutes(30);

    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly Lock gate = new();
    private readonly Dictionary<(Guid Bundle, Type Kind), (object Value, DateTimeOffset At)> entries = [];

    public T? Get<T>(Guid bundleId)
        where T : class
    {
        lock (gate)
        {
            Prune();
            return entries.TryGetValue((bundleId, typeof(T)), out var entry) ? (T)entry.Value : null;
        }
    }

    public void Set<T>(Guid bundleId, T value)
        where T : class
    {
        lock (gate)
        {
            Prune();
            entries[(bundleId, typeof(T))] = (value, clock.GetUtcNow());
            while (entries.Count > capacity)
            {
                entries.Remove(entries.MinBy(e => e.Value.At).Key);
            }
        }
    }

    private void Prune()
    {
        var oldest = clock.GetUtcNow() - Kept;
        foreach (var key in entries.Where(e => e.Value.At < oldest).Select(e => e.Key).ToList())
        {
            entries.Remove(key);
        }
    }
}
