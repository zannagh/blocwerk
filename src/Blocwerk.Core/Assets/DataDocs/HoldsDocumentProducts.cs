// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.HoldProducts;

namespace Blocwerk.Core.Assets.DataDocs;

/// <summary>
/// The <c>products</c> of the holds document: the shared products its holds are, as the wall shows them, and what that
/// says about each hold's set member and mount.
/// </summary>
internal static class HoldsDocumentProducts
{
    /// <summary>The products by id. A document is read by everyone of its audience, so as nobody in particular.</summary>
    public static async Task<Dictionary<Guid, HoldProductView>> ViewsAsync(
        BlocwerkDbContext db, Guid wallId, IEnumerable<Guid?> productIds, CancellationToken ct)
    {
        var ids = productIds.OfType<Guid>().Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var views = await HoldProductQueries.ViewsAsync(db, q => q.Where(p => ids.Contains(p.Id)), HoldProductViewer.Public, ct, wallId);
        return views.ToDictionary(v => v.Id);
    }

    /// <summary>The hold with what it says about its product, as far as the wall's version of the product still has it.</summary>
    public static HoldsDocumentHold Place(
        HoldsDocumentHold hold, Guid? member, HoldMounts? mount, IReadOnlyDictionary<Guid, HoldProductView> views)
    {
        var product = hold.Product is { } id ? views.GetValueOrDefault(id) : null;
        var (known, way) = HoldPlaceInProduct.Effective(product, member, mount);
        return hold with { SetMember = known, Mount = HoldMountNames.Of(way) };
    }

    /// <summary>The document's list, or null for none.</summary>
    public static List<HoldsDocumentProduct>? Map(Guid wallId, IReadOnlyDictionary<Guid, HoldProductView> views) =>
        views.Count == 0 ? null : [.. views.Values.OrderBy(v => v.Id).Select(v => Map(wallId, v))];

    private static HoldsDocumentProduct Map(Guid wallId, HoldProductView v) => new(
        v.Id,
        v.Manufacturer,
        v.Name,
        v.BuyUrl,
        v.ImageSha,
        HoldMountNames.Of(v.Mounts),
        v.SetMembers.Count == 0 ? null : [.. v.SetMembers.Select(m => new HoldsDocumentSetHold(m.Id, m.Name))],
        v.Prices.Count == 0 ? null : [.. v.Prices.Select(p => new HoldsDocumentPrice(p.Region.ToString(), p.Amount, p.Currency))],
        v.WallImageSha,
        v.Models.Count == 0
            ? null
            : [.. v.Models.Select(m => new HoldsDocumentModel(m.SetMember, m.Url(wallId, v.Id), m.Sha256, m.Bytes, m.OwnOfThisWall))]);
}
