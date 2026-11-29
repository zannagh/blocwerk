// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Blocwerk.Core.Access;

/// <summary>
/// Which walls a changed row belongs to, read from the model: its own <c>WallId</c>, else those of the rows its foreign
/// keys point at (an attempt's boulder, a boulder hold's boulder and hold). A new wall table is covered without a list.
/// It answers null when it cannot tell, and the guard then refuses: a type with no way to a wall that is not listed in
/// <see cref="WallLessEntities"/>, or a reference to wall data that cannot be followed.
/// </summary>
internal sealed class EntryWallResolver
{
    private const int MaxDepth = 4;

    private static readonly MethodInfo ReadWallIdMethod =
        typeof(EntryWallResolver).GetMethod(nameof(ReadWallIdAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    private readonly BlocwerkDbContext db;
    private readonly Dictionary<(Type, Guid), HashSet<Guid>?> cache = [];

    public EntryWallResolver(BlocwerkDbContext db) => this.db = db;

    /// <summary>The walls, empty for a row on none; null when that cannot be told.</summary>
    public Task<HashSet<Guid>?> WallsOfAsync(EntityEntry entry, CancellationToken ct) => WallsOfAsync(entry, 0, ct);

    private async Task<HashSet<Guid>?> WallsOfAsync(EntityEntry entry, int depth, CancellationToken ct)
    {
        if (entry.Entity is Wall wall)
        {
            return [wall.Id];
        }

        if (!WallReferences.Leads(entry.Metadata))
        {
            return WallLessEntities.Types.Contains(entry.Metadata.ClrType) ? [] : null;
        }

        if (entry.Metadata.FindProperty(WallReferences.WallId) is not null)
        {
            return ValuesOf(entry, WallReferences.WallId).OfType<Guid>().ToHashSet();
        }

        return depth < MaxDepth ? await FollowAsync(entry, depth, ct) : null;
    }

    private async Task<HashSet<Guid>?> FollowAsync(EntityEntry entry, int depth, CancellationToken ct)
    {
        var walls = new HashSet<Guid>();
        foreach (var key in WallReferences.Of(entry.Metadata))
        {
            if (key.Properties.Count != 1)
            {
                return null;
            }

            // An empty reference is a row that is on no wall that way; any other must be followed to the end.
            foreach (var value in ValuesOf(entry, key.Properties[0].Name).Where(v => v is not null))
            {
                if (value is not Guid id)
                {
                    return null;
                }

                var target = key.PrincipalEntityType;
                var found = target.ClrType == typeof(Wall) ? [id] : await WallsOfTargetAsync(target, id, depth + 1, ct);
                if (found is null)
                {
                    return null;
                }

                walls.UnionWith(found);
            }
        }

        return walls;
    }

    private async Task<HashSet<Guid>?> WallsOfTargetAsync(IEntityType type, Guid id, int depth, CancellationToken ct)
    {
        if (cache.TryGetValue((type.ClrType, id), out var known))
        {
            return known;
        }

        HashSet<Guid>? walls = null;
        if (type.FindProperty(WallReferences.WallId)?.ClrType == typeof(Guid))
        {
            var read = (Task<Guid?>)ReadWallIdMethod.MakeGenericMethod(type.ClrType).Invoke(null, [db, id, ct])!;
            walls = await read is { } wallId ? [wallId] : null;
        }

        // A target without its own wall, or one still being added in this very save. One that is nowhere stays unknown.
        if (walls is null && await db.FindAsync(type.ClrType, [id], ct) is { } row)
        {
            walls = await WallsOfAsync(db.Entry(row), depth, ct);
        }

        cache[(type.ClrType, id)] = walls;
        return walls;
    }

    // The value now and, for a row that already exists, the one it had: a row moved off a wall is still that wall's.
    private static IEnumerable<object?> ValuesOf(EntityEntry entry, string property)
    {
        var tracked = entry.Property(property);
        yield return tracked.CurrentValue;
        if (entry.State is EntityState.Modified or EntityState.Deleted)
        {
            yield return tracked.OriginalValue;
        }
    }

    private static async Task<Guid?> ReadWallIdAsync<T>(BlocwerkDbContext db, Guid id, CancellationToken ct)
        where T : class =>
        await db.Set<T>().IgnoreQueryFilters().AsNoTracking()
            .Where(e => EF.Property<Guid>(e, "Id") == id)
            .Select(e => (Guid?)EF.Property<Guid>(e, WallReferences.WallId))
            .FirstOrDefaultAsync(ct);
}
