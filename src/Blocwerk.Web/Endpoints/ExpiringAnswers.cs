// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// A small bounded memory of answers that expire. When it is full the expired answers go first, and if none are it is
/// emptied: it only ever forgets its own entries, so one kind of answer kept in its own instance cannot be pushed out by
/// a flood of another kind.
/// </summary>
/// <typeparam name="TKey">What an answer is kept under.</typeparam>
/// <typeparam name="TValue">The answer.</typeparam>
/// <param name="capacity">The most entries kept.</param>
/// <param name="lifetime">How long an answer is good for.</param>
internal sealed class ExpiringAnswers<TKey, TValue>(int capacity, TimeSpan lifetime)
    where TKey : notnull
{
    private readonly ConcurrentDictionary<TKey, (long Until, TValue Value)> entries = new();

    /// <summary>Gets how many answers are kept, expired ones included.</summary>
    public int Count => entries.Count;

    /// <summary>The answer kept under <paramref name="key"/>, while it is good.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The answer.</param>
    /// <returns>Whether a good answer is kept.</returns>
    public bool TryGet(TKey key, out TValue value)
    {
        if (entries.TryGetValue(key, out var kept) && kept.Until > Environment.TickCount64)
        {
            value = kept.Value;
            return true;
        }

        value = default!;
        return false;
    }

    /// <summary>Keeps <paramref name="value"/> under <paramref name="key"/> for the lifetime.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The answer.</param>
    public void Set(TKey key, TValue value)
    {
        if (entries.Count >= capacity)
        {
            var now = Environment.TickCount64;
            foreach (var expired in entries.Where(e => e.Value.Until <= now).Select(e => e.Key).ToList())
            {
                entries.TryRemove(expired, out _);
            }

            if (entries.Count >= capacity)
            {
                entries.Clear();
            }
        }

        entries[key] = (Environment.TickCount64 + (long)lifetime.TotalMilliseconds, value);
    }
}
