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
/// </summary>
internal sealed class EntryWallResolver
{
    private const int MaxDepth = 4;
    private const string WallIdName = "WallId";

    private static readonly MethodInfo ReadWallIdMethod =
        typeof(EntryWallResolver).GetMethod(nameof(ReadWallIdAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    private readonly BlocwerkDbContext db;
    private readonly Dictionary<(Type, Guid), HashSet<Guid>> cache = [];

    public EntryWallResolver(BlocwerkDbContext db) => this.db = db;

    public Task<HashSet<Guid>> WallsOfAsync(EntityEntry entry, CancellationToken ct) => WallsOfAsync(entry, 0, ct);

    private async Task<HashSet<Guid>> WallsOfAsync(EntityEntry entry, int depth, CancellationToken ct)
    {
        var walls = new HashSet<Guid>();
        if (entry.Entity is Wall wall)
        {
            walls.Add(wall.Id);
            return walls;
        }

        if (entry.Metadata.FindProperty(WallIdName) is not null)
        {
            var property = entry.Property(WallIdName);
            Add(walls, property.CurrentValue);
            Add(walls, entry.State == EntityState.Added ? null : property.OriginalValue);
            return walls;
        }

        if (depth >= MaxDepth)
        {
            return walls;
        }

        foreach (var key in entry.Metadata.GetForeignKeys())
        {
            var principal = key.PrincipalEntityType.ClrType;
            if (principal == typeof(User) || principal == typeof(Activity) || key.Properties.Count != 1)
            {
                continue;
            }

            if (entry.Property(key.Properties[0].Name).CurrentValue is not Guid id)
            {
                continue;
            }

            walls.UnionWith(principal == typeof(Wall) ? [id] : await WallsOfPrincipalAsync(key.PrincipalEntityType, id, depth + 1, ct));
        }

        return walls;
    }

    private async Task<HashSet<Guid>> WallsOfPrincipalAsync(IEntityType type, Guid id, int depth, CancellationToken ct)
    {
        if (cache.TryGetValue((type.ClrType, id), out var known))
        {
            return known;
        }

        HashSet<Guid> walls = [];
        if (type.FindProperty(WallIdName)?.ClrType == typeof(Guid))
        {
            var read = (Task<Guid?>)ReadWallIdMethod.MakeGenericMethod(type.ClrType).Invoke(null, [db, id, ct])!;
            Add(walls, await read);
        }

        // A principal without its own wall, or one still being added in this very save.
        if (walls.Count == 0 && await db.FindAsync(type.ClrType, [id], ct) is { } row)
        {
            walls = await WallsOfAsync(db.Entry(row), depth, ct);
        }

        cache[(type.ClrType, id)] = walls;
        return walls;
    }

    private static async Task<Guid?> ReadWallIdAsync<T>(BlocwerkDbContext db, Guid id, CancellationToken ct)
        where T : class =>
        await db.Set<T>().IgnoreQueryFilters().AsNoTracking()
            .Where(e => EF.Property<Guid>(e, "Id") == id)
            .Select(e => (Guid?)EF.Property<Guid>(e, WallIdName))
            .FirstOrDefaultAsync(ct);

    private static void Add(HashSet<Guid> walls, object? value)
    {
        if (value is Guid id)
        {
            walls.Add(id);
        }
    }
}
