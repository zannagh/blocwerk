// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>
/// A merged product's shapes move to the kept one, to the hold of the same id or name. Where both have a shape for the
/// same hold, the kept one's stays. Taken before the merge writes, moved after it.
/// </summary>
internal sealed class HoldModelMoves
{
    private readonly Guid from;
    private readonly List<HoldSetMember> names;

    private HoldModelMoves(Guid from, List<HoldSetMember> names) => (this.from, this.names) = (from, names);

    /// <summary>Reads the names the merged product's set holds go by, shared and on each wall.</summary>
    public static async Task<HoldModelMoves> BeforeAsync(BlocwerkDbContext db, HoldProduct from)
    {
        var own = await db.WallHoldProducts.AsNoTracking()
            .Where(o => o.ProductId == from.Id && (o.Changed & WallProductFields.SetMembers) != 0)
            .Select(o => o.SetMembers)
            .ToListAsync();
        return new HoldModelMoves(from.Id, [.. (from.SetMembers ?? []).Concat(own.SelectMany(s => s ?? []))]);
    }

    public async Task MoveAsync(BlocwerkDbContext db, HoldProduct into)
    {
        var rows = await db.HoldProductModels.Where(m => m.ProductId == from || m.ProductId == into.Id).ToListAsync();
        if (rows.All(m => m.ProductId != from))
        {
            return;
        }

        var own = await db.WallHoldProducts.AsNoTracking()
            .Where(o => o.ProductId == into.Id && (o.Changed & WallProductFields.SetMembers) != 0)
            .ToDictionaryAsync(o => o.WallId, o => o.SetMembers);
        foreach (var moving in rows.Where(m => m.ProductId == from).ToList())
        {
            var set = moving.WallId is { } wall && own.TryGetValue(wall, out var mine) ? mine : into.SetMembers;
            var key = Match(moving.SetMemberId, set);
            if (key is null || rows.Any(m => m.ProductId == into.Id && m.WallId == moving.WallId && m.SetMemberId == key))
            {
                db.HoldProductModels.Remove(moving);
                rows.Remove(moving);
                continue;
            }

            (moving.ProductId, moving.SetMemberId) = (into.Id, key.Value);
            moving.Version++;
        }

        await db.SaveChangesAsync();
    }

    private Guid? Match(Guid member, IReadOnlyList<HoldSetMember>? set)
    {
        var keys = HoldModelViews.Keys(set);
        if (keys.Contains(member))
        {
            return member;
        }

        var called = names.Where(n => n.Id == member).Select(n => n.Name).ToList();
        return set?.FirstOrDefault(m => called.Contains(m.Name, StringComparer.OrdinalIgnoreCase))?.Id;
    }
}
