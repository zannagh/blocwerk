// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>Which shapes a wall shows: its own for a product and hold of the set, else everybody's.</summary>
internal static class HoldModelViews
{
    public static async Task<List<HoldProductView>> ApplyAsync(
        BlocwerkDbContext db, Guid wallId, List<HoldProductView> views, CancellationToken ct)
    {
        var ids = views.Select(v => v.Id).ToList();
        var rows = await db.HoldProductModels.AsNoTracking()
            .Where(m => ids.Contains(m.ProductId) && (m.WallId == wallId || m.WallId == null))
            .ToListAsync(ct);
        if (rows.Count == 0)
        {
            return views;
        }

        var shared = await SharedShownAsync(db, wallId, ids, ct);
        return [.. views.Select(v => v with { Models = Of(v, rows.Where(m => m.ProductId == v.Id), shared.Contains(v.Id)) })];
    }

    /// <summary>The products whose shared shape the wall may show: approved ones, and one waiting that was added on it.</summary>
    public static async Task<HashSet<Guid>> SharedShownAsync(BlocwerkDbContext db, Guid wallId, List<Guid> ids, CancellationToken ct) =>
        [.. await db.HoldProducts.AsNoTracking()
            .Where(p => ids.Contains(p.Id)
                && (p.Approval == HoldApproval.Approved || (p.CreatedOnWallId == wallId && p.Approval == HoldApproval.Waiting)))
            .Select(p => p.Id)
            .ToListAsync(ct)];

    public static HoldModelView View(HoldProductModel row) => new(
        row.SetMemberId == Guid.Empty ? null : row.SetMemberId, HoldProductQueries.Hex(row.Sha256)!, row.Bytes, row.WallId is not null);

    /// <summary>The keys shapes of a product with this set can have: its holds, or the one for no set.</summary>
    public static List<Guid> Keys(IReadOnlyList<HoldSetMember>? set) =>
        set is { Count: > 0 } ? [.. set.Select(m => m.Id)] : [Guid.Empty];

    private static List<HoldModelView> Of(HoldProductView view, IEnumerable<HoldProductModel> rows, bool sharedShown)
    {
        var usable = rows.Where(m => m.WallId is not null || sharedShown).ToList();
        return [.. Keys(view.SetMembers)
            .Select(key => usable.Where(m => m.SetMemberId == key).OrderBy(m => m.WallId is null).FirstOrDefault())
            .OfType<HoldProductModel>()
            .Select(View)];
    }
}
