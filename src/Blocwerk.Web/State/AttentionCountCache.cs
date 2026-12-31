// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;

namespace Blocwerk.Web.State;

/// <summary>
/// The last count of each person, for every circuit of this server: a full page load starts a new circuit, which would
/// else ask the database again. Forgotten as a whole after an answer, which can change other people's counts too.
/// </summary>
public sealed class AttentionCountCache(TimeProvider? clock = null)
{
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly ConcurrentDictionary<Guid, (int Count, DateTimeOffset At)> counts = new();

    /// <summary>The person's count, when one is younger than <see cref="AttentionCountState.Fresh"/>.</summary>
    public int? Find(Guid userId) =>
        counts.TryGetValue(userId, out var found) && time.GetUtcNow() - found.At < AttentionCountState.Fresh ? found.Count : null;

    /// <summary>Keeps a count that was just read.</summary>
    public void Keep(Guid userId, int count) => counts[userId] = (count, time.GetUtcNow());

    /// <summary>Drops every count.</summary>
    public void Clear() => counts.Clear();
}
