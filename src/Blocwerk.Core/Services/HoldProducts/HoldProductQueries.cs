// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>Reads of the shared products: views, merge resolution, and the walls that show a product.</summary>
internal static class HoldProductQueries
{
    /// <summary>
    /// The live product <paramref name="productId"/> became, following merges to the end (merges flatten chains, but a
    /// merge that ran while another was saving can leave one more step), or null when there is no such product. A loop,
    /// which the merge locks prevent, stops at the first product seen twice.
    /// </summary>
    public static async Task<Guid?> ResolveAsync(BlocwerkDbContext db, Guid productId, CancellationToken ct = default)
    {
        var seen = new HashSet<Guid>();
        var current = productId;
        while (seen.Add(current))
        {
            var step = await db.HoldProducts.AsNoTracking()
                .Where(p => p.Id == current)
                .Select(p => new { p.MergedIntoId })
                .FirstOrDefaultAsync(ct);
            if (step is null)
            {
                return null;
            }

            if (step.MergedIntoId is not { } next)
            {
                return current;
            }

            current = next;
        }

        return current;
    }

    /// <summary>The live product of each of <paramref name="productIds"/> (see <see cref="ResolveAsync"/>); ids of no product are left out.</summary>
    public static async Task<Dictionary<Guid, Guid>> ResolveManyAsync(BlocwerkDbContext db, IEnumerable<Guid> productIds, CancellationToken ct = default)
    {
        var resolved = new Dictionary<Guid, Guid>();
        foreach (var id in productIds.Distinct())
        {
            if (await ResolveAsync(db, id, ct) is { } live)
            {
                resolved[id] = live;
            }
        }

        return resolved;
    }

    /// <summary>
    /// Points every tracked, changed hold whose product was merged at the live product, before the save. A journal revert
    /// writes a hold's old product id back as it was, and that product may have been merged since.
    /// </summary>
    public static async Task ResolveTrackedHoldsAsync(BlocwerkDbContext db, CancellationToken ct)
    {
        var holds = db.ChangeTracker.Entries<Hold>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified && e.Entity.HoldProductId is not null)
            .Select(e => e.Entity)
            .ToList();
        var live = await ResolveManyAsync(db, holds.Select(h => h.HoldProductId!.Value), ct);
        foreach (var hold in holds)
        {
            var was = hold.HoldProductId!.Value;
            hold.HoldProductId = live.TryGetValue(was, out var id) ? id : null;
            if (hold.SetMemberId is not { } member)
            {
                continue;
            }

            var now = hold.HoldProductId is { } kept ? await HoldSetRemap.MemberAsync(db, hold.WallId, was, kept, member, ct) : null;

            // Of the same product, a name that is nowhere any more stays: it reads as none.
            hold.SetMemberId = now ?? (hold.HoldProductId == was ? member : null);
        }
    }

    /// <summary>
    /// The product id a hold edit stores for <paramref name="productId"/>: null stays null, a merged product's id becomes
    /// the product it was merged into, and an id of no product is refused.
    /// </summary>
    public static async Task<Guid?> CurrentForHoldAsync(BlocwerkDbContext db, Guid? productId) =>
        productId is not { } id ? null
        : await ResolveAsync(db, id) ?? throw new UserFacingException("That hold product no longer exists. Reload the page.");

    /// <summary>The views of current products matching <paramref name="filter"/>, by manufacturer and name.</summary>
    /// <remarks>
    /// Shaped for <paramref name="viewer"/> (<see cref="HoldProductViewer"/>): a product that isn't approved keeps its name
    /// but loses its link and picture, and a proposed change is left out, unless the reader is its creator or an app admin.
    /// </remarks>
    public static async Task<List<HoldProductView>> ViewsAsync(
        BlocwerkDbContext db,
        Func<IQueryable<HoldProduct>, IQueryable<HoldProduct>> filter,
        HoldProductViewer viewer,
        CancellationToken ct = default,
        Guid? wallId = null)
    {
        var rows = await filter(db.HoldProducts.AsNoTracking().Where(p => p.MergedIntoId == null))
            .Join(db.HoldManufacturers, p => p.ManufacturerId, m => m.Id, (p, m) => new HoldProductRow(
                p.Id, p.ManufacturerId, m.Name, p.Name, p.BuyUrl, p.ImageSha256, p.Approval, p.CreatedByUserId,
                p.ProposalApproval, p.ProposedName, p.ProposedBuyUrl, p.ProposedImageSha256)
            {
                Mounts = p.Mounts, SetMembers = p.SetMembers, Prices = p.Prices, CreatedOnWallId = p.CreatedOnWallId,
            })
            .ToListAsync(ct);
        List<HoldProductView> views = [.. rows.Select(r => r.ViewFor(viewer, wallId))];
        if (wallId is { } wall)
        {
            views = await HoldProductOverlay.ApplyAsync(db, wall, views, ct);
            views = await Shapes.HoldModelViews.ApplyAsync(db, wall, views, ct);
        }

        return [.. views.OrderBy(v => v.Manufacturer, StringComparer.OrdinalIgnoreCase).ThenBy(v => v.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>One current product's view, following a merge; null when there is none.</summary>
    public static async Task<HoldProductView?> ViewAsync(
        BlocwerkDbContext db, Guid productId, HoldProductViewer viewer, CancellationToken ct = default, Guid? wallId = null) =>
        await ResolveAsync(db, productId, ct) is { } id
            ? (await ViewsAsync(db, q => q.Where(p => p.Id == id), viewer, ct, wallId)).FirstOrDefault()
            : null;

    /// <summary>The walls where a live hold is one of <paramref name="productIds"/>: the walls a change of them shows on.</summary>
    public static async Task<List<Guid>> WallsShowingAsync(BlocwerkDbContext db, IReadOnlyCollection<Guid> productIds, CancellationToken ct = default)
    {
        var candidates = await db.Holds.AsNoTracking()
            .Where(h => h.HoldProductId != null && productIds.Contains(h.HoldProductId.Value))
            .Join(db.Walls.IgnoreQueryFilters(), h => h.WallId, w => w.Id, (h, w) => new { h.WallId, w.CurrentGeneration })
            .Distinct()
            .ToListAsync(ct);

        // Live is more than the current generation: after an update of some panels, the others keep their older holds.
        var showing = new List<Guid>();
        foreach (var wall in candidates)
        {
            var panels = await LiveWallHolds.LoadPanelIdsAsync(db, wall.WallId, ct);
            if (await LiveWallHolds.Query(db, wall.WallId, wall.CurrentGeneration, panels)
                    .AnyAsync(h => h.HoldProductId != null && productIds.Contains(h.HoldProductId.Value), ct))
            {
                showing.Add(wall.WallId);
            }
        }

        return showing;
    }

    /// <summary>Lower-case hex of a hash, or null.</summary>
    public static string? Hex(byte[]? sha) => sha is null ? null : Convert.ToHexStringLower(sha);
}
