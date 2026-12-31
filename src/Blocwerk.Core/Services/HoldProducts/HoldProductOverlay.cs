// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>
/// The one place a wall's own version is laid over the shared product. Every read for a wall comes through here
/// (<see cref="HoldProductQueries.ViewsAsync"/> with a wall). What a wall changed shows to everybody who sees that wall,
/// whatever the reader may see of the shared product.
/// </summary>
internal static class HoldProductOverlay
{
    public static async Task<List<HoldProductView>> ApplyAsync(
        BlocwerkDbContext db, Guid wallId, List<HoldProductView> views, CancellationToken ct)
    {
        var ids = views.Select(v => v.Id).ToList();
        var own = await db.WallHoldProducts.AsNoTracking()
            .Where(o => o.WallId == wallId && ids.Contains(o.ProductId))
            .ToDictionaryAsync(o => o.ProductId, ct);
        return [.. views.Select(v => own.TryGetValue(v.Id, out var o) ? Apply(v, o) : v)];
    }

    public static HoldProductView Apply(HoldProductView view, WallHoldProduct own)
    {
        bool Has(WallProductFields field) => own.Changed.HasFlag(field);
        return view with
        {
            Name = Has(WallProductFields.Name) ? own.Name ?? view.Name : view.Name,
            BuyUrl = Has(WallProductFields.BuyUrl) ? own.BuyUrl : view.BuyUrl,
            WallImageSha = Has(WallProductFields.Image) ? HoldProductQueries.Hex(own.ImageSha256) : view.WallImageSha,
            Mounts = Has(WallProductFields.Mounts) ? own.Mounts : view.Mounts,
            SetMembers = Has(WallProductFields.SetMembers) ? own.SetMembers ?? [] : view.SetMembers,
            Prices = Has(WallProductFields.Prices) ? own.Prices ?? [] : view.Prices,
            Own = own.Changed,
            OwnVersion = new WallProductVersion(own.Id, own.Version),
        };
    }
}
