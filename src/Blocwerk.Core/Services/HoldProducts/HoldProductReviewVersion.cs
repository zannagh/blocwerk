// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using System.Text;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>
/// What an app admin looked at in the approval queue, as one short string: the product's name, link and picture and those
/// of a proposed change, with both states. A decision names it, and is refused when the product changed since (its
/// creator can still edit a waiting product or proposal while the queue is open), so unreviewed content is never shared.
/// </summary>
public static class HoldProductReviewVersion
{
    /// <summary>The version of <paramref name="product"/> as an app admin sees it.</summary>
    /// <param name="product">The product, read for an app admin.</param>
    /// <returns>A short hash of everything the queue shows.</returns>
    public static string Of(HoldProductView product)
    {
        var p = product.Proposal;
        var text = string.Join('\u001f', product.Name, product.BuyUrl, product.ImageSha, product.Approval, product.Manufacturer, p?.Approval, p?.Name, p?.BuyUrl, p?.ImageSha);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
    }
}
