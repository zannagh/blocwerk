// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>
/// Moves a wall's holds of one product from one set of names to another when two products become one: the same id stays,
/// else the member with the same name, else none.
/// </summary>
internal static class HoldSetRemap
{
    /// <summary>
    /// Rewrites the holds (every generation, so an undo or an older view stays right) and returns how many live ones lost
    /// their set name. Runs inside <see cref="HoldProductFeed.RunAsync{T}"/>, whose resync covers the bulk write.
    /// </summary>
    public static async Task<int> WallAsync(
        BlocwerkDbContext db, Guid wallId, Guid productId,
        IReadOnlyList<HoldSetMember>? before, IReadOnlyList<HoldSetMember>? after)
    {
        var lost = 0;
        foreach (var member in before ?? [])
        {
            var next = Match(member, after);
            if (next == member.Id)
            {
                continue;
            }

            if (next is null)
            {
                lost += await HoldSetLosses.CountAsync(db, productId, [wallId], [member], []);
            }

            await HoldProductFeed.RenameSetAsync(db, wallId, productId, member.Id, next);
        }

        return lost;
    }

    /// <summary>
    /// The member of <paramref name="into"/> (as the wall sees it) for <paramref name="member"/> as an undo writes it back:
    /// itself, else the one with the name it had in <paramref name="was"/>, in the product or in one merged into it.
    /// </summary>
    public static async Task<Guid?> MemberAsync(BlocwerkDbContext db, Guid wallId, Guid was, Guid into, Guid member, CancellationToken ct)
    {
        var own = await db.WallHoldProducts.AsNoTracking()
            .FirstOrDefaultAsync(o => o.WallId == wallId && o.ProductId == into && (o.Changed & WallProductFields.SetMembers) != 0, ct);
        var sets = await db.HoldProducts.AsNoTracking()
            .Where(p => p.Id == into || p.Id == was || p.MergedIntoId == into)
            .Select(p => new { p.Id, p.SetMembers })
            .ToListAsync(ct);
        var after = own is not null ? own.SetMembers : sets.FirstOrDefault(p => p.Id == into)?.SetMembers;
        if (after?.Any(m => m.Id == member) == true)
        {
            return member;
        }

        var named = sets.SelectMany(p => p.SetMembers ?? []).FirstOrDefault(m => m.Id == member);
        return named is null ? null : Match(named, after);
    }

    private static Guid? Match(HoldSetMember member, IReadOnlyList<HoldSetMember>? after) =>
        after?.FirstOrDefault(m => m.Id == member.Id)?.Id
        ?? after?.FirstOrDefault(m => string.Equals(m.Name, member.Name, StringComparison.OrdinalIgnoreCase))?.Id;
}
