// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using System.Text;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>The shared data of a product as one short string: what an app admin's edit would write over.</summary>
public static class SharedProductVersion
{
    public static string Of(HoldProductView product)
    {
        var text = string.Join(
            '\u001f',
            product.ManufacturerId,
            product.Name,
            product.BuyUrl,
            product.ImageSha,
            product.Mounts,
            string.Join('\u001e', product.SetMembers.Select(m => $"{m.Id}={m.Name}")),
            string.Join('\u001e', product.Prices.OrderBy(p => p.Region).Select(p => FormattableString.Invariant($"{p.Region}={p.Amount:0.00} {p.Currency}"))));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
    }
}
