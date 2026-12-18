// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;

namespace Blocwerk.Core.Public;

/// <summary>
/// The avatar handles of one visit, worked out once and kept for a short while: a page asks for many pictures, and
/// without this every request would load the wall's members and hash each of them. A handle is looked up in a dictionary,
/// in the same time whoever it belongs to. Only which handle is whose is kept; whether the person may be shown, and how,
/// is asked again on every request. At most <see cref="MaxVisits"/> visits are kept, the oldest go first.
/// </summary>
public sealed class VisitHandles(TimeProvider? clock = null)
{
    /// <summary>The most visits kept at once.</summary>
    public const int MaxVisits = 512;

    /// <summary>How long a visit's handles are kept before the members are read again.</summary>
    public static readonly TimeSpan KeptFor = TimeSpan.FromMinutes(5);

    private readonly Dictionary<string, (DateTimeOffset At, IReadOnlyDictionary<string, Guid> Handles)> visits = new(StringComparer.Ordinal);
    private readonly Lock gate = new();
    private readonly TimeProvider clock = clock ?? TimeProvider.System;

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

    /// <summary>The person a handle of this visit belongs to, or null.</summary>
    /// <param name="db">An ordinary context, to read the wall's people when the visit is not kept.</param>
    /// <param name="key">The visit.</param>
    /// <param name="handle">The handle from the route.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The user id, which stays on the server, or null.</returns>
    public async Task<Guid?> FindAsync(BlocwerkDbContext db, VisitKey key, string handle, CancellationToken ct)
    {
        var name = $"{key.WallId:N}:{key.CacheName}";
        var now = clock.GetUtcNow();
        IReadOnlyDictionary<string, Guid>? handles = null;
        lock (gate)
        {
            if (visits.TryGetValue(name, out var kept) && now - kept.At < KeptFor)
            {
                handles = kept.Handles;
            }
        }

        if (handles is null)
        {
            var people = await PublicPeople.OfWallAsync(db, key.WallId, ct);
            handles = people.ToDictionary(p => VisitorIdentities.HandleOf(key, p.Id), p => p.Id, StringComparer.Ordinal);
            Keep(name, now, handles);
        }

        return handles.TryGetValue(handle, out var userId) ? userId : null;
    }

    private void Keep(string name, DateTimeOffset now, IReadOnlyDictionary<string, Guid> handles)
    {
        lock (gate)
        {
            if (visits.Count >= MaxVisits && !visits.ContainsKey(name))
            {
                foreach (var old in visits.OrderBy(v => v.Value.At).Take(MaxVisits / 4).Select(v => v.Key).ToList())
                {
                    visits.Remove(old);
                }
            }

            visits[name] = (now, handles);
        }
    }
}
