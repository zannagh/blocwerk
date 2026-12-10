// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services.HoldProducts;

namespace Blocwerk.Core.Assets.DataDocs;

/// <summary>The <c>products</c> of the holds document: the shared products its holds are, by id, or null for none.</summary>
internal static class HoldsDocumentProducts
{
    public static async Task<List<HoldsDocumentProduct>?> ForAsync(BlocwerkDbContext db, IEnumerable<Guid?> productIds, CancellationToken ct)
    {
        var ids = productIds.OfType<Guid>().Distinct().ToList();
        if (ids.Count == 0)
        {
            return null;
        }

        // A document is read by everyone of its audience: a product that isn't approved is listed by its name only.
        var views = await HoldProductQueries.ViewsAsync(db, q => q.Where(p => ids.Contains(p.Id)), HoldProductViewer.Public, ct);
        return [.. views.OrderBy(v => v.Id).Select(v => new HoldsDocumentProduct(v.Id, v.Manufacturer, v.Name, v.BuyUrl, v.ImageSha))];
    }
}
