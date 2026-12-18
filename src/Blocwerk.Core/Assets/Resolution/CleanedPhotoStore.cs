// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Assets.Resolution;

/// <summary>
/// Cleaned photos kept in memory by key, up to a number of bytes in all: when a new one does not fit, the least recently
/// used go first. A photo larger than the whole budget is not kept.
/// </summary>
/// <param name="maxBytes">The most bytes kept.</param>
internal sealed class CleanedPhotoStore(long maxBytes)
{
    private readonly Dictionary<string, LinkedListNode<(string Key, byte[] Bytes)>> index = new(StringComparer.Ordinal);
    private readonly LinkedList<(string Key, byte[] Bytes)> recent = new();
    private readonly Lock gate = new();
    private long keptBytes;

    /// <summary>Gets the bytes kept right now.</summary>
    public long KeptBytes
    {
        get
        {
            lock (gate)
            {
                return keptBytes;
            }
        }
    }

    /// <summary>The kept bytes for <paramref name="key"/>, which become the most recently used, or null.</summary>
    public byte[]? Find(string key)
    {
        lock (gate)
        {
            if (!index.TryGetValue(key, out var node))
            {
                return null;
            }

            recent.Remove(node);
            recent.AddFirst(node);
            return node.Value.Bytes;
        }
    }

    /// <summary>Keeps <paramref name="bytes"/> under <paramref name="key"/> and drops the least recently used until the budget holds.</summary>
    public void Keep(string key, byte[] bytes)
    {
        if (bytes.LongLength > maxBytes)
        {
            return;
        }

        lock (gate)
        {
            if (index.ContainsKey(key))
            {
                return;
            }

            index[key] = recent.AddFirst((key, bytes));
            keptBytes += bytes.LongLength;
            while (keptBytes > maxBytes && recent.Last is { } oldest)
            {
                recent.RemoveLast();
                index.Remove(oldest.Value.Key);
                keptBytes -= oldest.Value.Bytes.LongLength;
            }
        }
    }
}
