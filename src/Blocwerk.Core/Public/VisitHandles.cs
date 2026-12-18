// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;

namespace Blocwerk.Core.Public;

/// <summary>
/// The avatar handles of one visit, worked out once and kept for a short while: a page asks for many pictures, and
/// without this every request would load the wall's members and hash each of them. The map is built once per visit and
/// wall even when a page's first pictures are asked for at the same moment (they wait for the one build). A handle is
/// looked up in a dictionary, in the same time whoever it belongs to. Only which handle is whose is kept; whether the
/// person may be shown, and how, is asked again on every request. At most <see cref="MaxVisits"/> visits are kept, the
/// oldest go first.
/// </summary>
/// <param name="people">Ordinary contexts, to read a wall's people.</param>
/// <param name="clock">The clock.</param>
public sealed class VisitHandles(RootDbContextFactory people, TimeProvider? clock = null)
{
    /// <summary>The most visits kept at once.</summary>
    public const int MaxVisits = 512;

    /// <summary>How long a visit's handles are kept before the members are read again.</summary>
    public static readonly TimeSpan KeptFor = TimeSpan.FromMinutes(5);

    private readonly Dictionary<string, (DateTimeOffset At, Task<IReadOnlyDictionary<string, Guid>> Handles)> visits = new(StringComparer.Ordinal);
    private readonly Lock gate = new();
    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private int builds;

    /// <summary>Gets how many visits are kept right now.</summary>
    public int Count
    {
        get
        {
            lock (gate)
            {
                return visits.Count;
            }
        }
    }

    /// <summary>Gets how many times a map was built (tests).</summary>
    public int Builds => Volatile.Read(ref builds);

    /// <summary>The person a handle of this visit belongs to, or null.</summary>
    /// <param name="key">The visit.</param>
    /// <param name="handle">The handle from the route.</param>
    /// <returns>The user id, which stays on the server, or null.</returns>
    public async Task<Guid?> FindAsync(VisitKey key, string handle)
    {
        var name = $"{key.WallId:N}:{key.CacheName}";
        Task<IReadOnlyDictionary<string, Guid>> handles;
        lock (gate)
        {
            var now = clock.GetUtcNow();
            if (!visits.TryGetValue(name, out var kept) || now - kept.At >= KeptFor || kept.Handles.IsFaulted)
            {
                MakeRoom(name);
                kept = (now, BuildAsync(key));
                visits[name] = kept;
            }

            handles = kept.Handles;
        }

        return (await handles).TryGetValue(handle, out var userId) ? userId : null;
    }

    // On no caller's token and its own context: everyone who asked for this visit waits for this one read.
    private async Task<IReadOnlyDictionary<string, Guid>> BuildAsync(VisitKey key)
    {
        Interlocked.Increment(ref builds);
        await using var db = people.CreateDbContext();
        var members = await PublicPeople.OfWallAsync(db, key.WallId, CancellationToken.None);
        return members.ToDictionary(p => VisitorIdentities.HandleOf(key, p.Id), p => p.Id, StringComparer.Ordinal);
    }

    private void MakeRoom(string name)
    {
        if (visits.Count < MaxVisits || visits.ContainsKey(name))
        {
            return;
        }

        foreach (var old in visits.OrderBy(v => v.Value.At).Take(MaxVisits / 4).Select(v => v.Key).ToList())
        {
            visits.Remove(old);
        }
    }
}
