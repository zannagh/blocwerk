// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>
/// A merged product's shapes move to the kept one, and the kept one's own follow its set, each to the hold of the same id
/// or name. Where two come to one hold, the kept one's stays. Taken before the merge writes, moved after it.
/// </summary>
internal sealed class HoldModelMoves
{
    private readonly Guid from;
    private readonly List<HoldSetMember> names;

    private HoldModelMoves(Guid from, List<HoldSetMember> names) => (this.from, this.names) = (from, names);

    /// <summary>Reads the names both products' set holds go by, shared and on each wall.</summary>
    public static async Task<HoldModelMoves> BeforeAsync(BlocwerkDbContext db, HoldProduct from, HoldProduct into)
    {
        Guid[] both = [from.Id, into.Id];
        var own = await db.WallHoldProducts.AsNoTracking()
            .Where(o => both.Contains(o.ProductId) && (o.Changed & WallProductFields.SetMembers) != 0)
            .Select(o => o.SetMembers)
            .ToListAsync();
        return new HoldModelMoves(from.Id, [.. (from.SetMembers ?? []).Concat(into.SetMembers ?? []).Concat(own.SelectMany(s => s ?? []))]);
    }

    /// <summary>Moves and prunes; returns how many shapes went. Saves.</summary>
    public async Task<int> MoveAsync(BlocwerkDbContext db, HoldProduct into)
    {
        var rows = await db.HoldProductModels.Where(m => m.ProductId == from || m.ProductId == into.Id).ToListAsync();
        if (rows.Count == 0)
        {
            return 0;
        }

        var own = await db.WallHoldProducts.AsNoTracking()
            .Where(o => o.ProductId == into.Id && (o.Changed & WallProductFields.SetMembers) != 0)
            .ToDictionaryAsync(o => o.WallId, o => o.SetMembers);
        var taken = new HashSet<(Guid? Wall, Guid Member)>();
        var lost = 0;
        foreach (var row in rows.OrderBy(m => m.ProductId == from))
        {
            // Everybody's shape may be of a hold any set has; a wall's is of a hold of that wall's set.
            List<IReadOnlyList<HoldSetMember>?> sets = row.WallId is { } wall
                ? [own.TryGetValue(wall, out var mine) ? mine : into.SetMembers]
                : [into.SetMembers, .. own.Values];
            if (Match(row.SetMemberId, sets) is not { } key || !taken.Add((row.WallId, key)))
            {
                db.HoldProductModels.Remove(row);
                lost++;
            }
            else if (row.ProductId != into.Id || row.SetMemberId != key)
            {
                (row.ProductId, row.SetMemberId) = (into.Id, key);
                row.Version++;
            }
        }

        await db.SaveChangesAsync();
        return lost;
    }

    private Guid? Match(Guid member, List<IReadOnlyList<HoldSetMember>?> sets)
    {
        if (sets.Any(set => HoldModelViews.Keys(set).Contains(member)))
        {
            return member;
        }

        var called = names.Where(n => n.Id == member).Select(n => n.Name).ToList();
        return sets.SelectMany(set => set ?? []).FirstOrDefault(m => called.Contains(m.Name, StringComparer.OrdinalIgnoreCase))?.Id;
    }
}
