// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>Reads of the shared products: views, merge resolution, and the walls that show a product.</summary>
internal static class HoldProductQueries
{
    /// <summary>The current id of <paramref name="productId"/> (merges are one step deep), or null when there is no such product.</summary>
    public static async Task<Guid?> ResolveAsync(BlocwerkDbContext db, Guid productId, CancellationToken ct = default) =>
        await db.HoldProducts.AsNoTracking()
            .Where(p => p.Id == productId)
            .Select(p => (Guid?)(p.MergedIntoId ?? p.Id))
            .FirstOrDefaultAsync(ct);

    /// <summary>
    /// The product id a hold edit stores for <paramref name="productId"/>: null stays null, a merged product's id becomes
    /// the product it was merged into, and an id of no product is refused.
    /// </summary>
    public static async Task<Guid?> CurrentForHoldAsync(BlocwerkDbContext db, Guid? productId) =>
        productId is not { } id ? null
        : await ResolveAsync(db, id) ?? throw new UserFacingException("That hold product no longer exists. Reload the page.");

    /// <summary>The views of current products matching <paramref name="filter"/>, by manufacturer and name.</summary>
    public static async Task<List<HoldProductView>> ViewsAsync(
        BlocwerkDbContext db, Func<IQueryable<HoldProduct>, IQueryable<HoldProduct>> filter, CancellationToken ct = default)
    {
        var rows = await filter(db.HoldProducts.AsNoTracking().Where(p => p.MergedIntoId == null))
            .Join(db.HoldManufacturers, p => p.ManufacturerId, m => m.Id, (p, m) => new
            {
                p.Id, p.ManufacturerId, Manufacturer = m.Name, p.Name, p.BuyUrl, p.ImageSha256,
            })
            .ToListAsync(ct);
        return
        [
            .. rows.OrderBy(r => r.Manufacturer, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                .Select(r => new HoldProductView(r.Id, r.ManufacturerId, r.Manufacturer, r.Name, r.BuyUrl, Hex(r.ImageSha256))),
        ];
    }

    /// <summary>One current product's view, following a merge; null when there is none.</summary>
    public static async Task<HoldProductView?> ViewAsync(BlocwerkDbContext db, Guid productId, CancellationToken ct = default) =>
        await ResolveAsync(db, productId, ct) is { } id
            ? (await ViewsAsync(db, q => q.Where(p => p.Id == id), ct)).FirstOrDefault()
            : null;

    /// <summary>The walls where a live hold is one of <paramref name="productIds"/>: the walls a change of them shows on.</summary>
    public static Task<List<Guid>> WallsShowingAsync(BlocwerkDbContext db, IReadOnlyCollection<Guid> productIds, CancellationToken ct = default) =>
        db.Holds.AsNoTracking()
            .Where(h => h.HoldProductId != null && productIds.Contains(h.HoldProductId.Value))
            .Join(db.Walls.IgnoreQueryFilters(), h => h.WallId, w => w.Id, (h, w) => new { h.WallId, h.Generation, w.CurrentGeneration })
            .Where(x => x.Generation == x.CurrentGeneration)
            .Select(x => x.WallId)
            .Distinct()
            .ToListAsync(ct);

    /// <summary>Lower-case hex of a hash, or null.</summary>
    public static string? Hex(byte[]? sha) => sha is null ? null : Convert.ToHexStringLower(sha);
}
