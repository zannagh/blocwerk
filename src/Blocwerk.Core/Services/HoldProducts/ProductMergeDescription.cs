// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>Says what a merge of two products drops, read before anything is written.</summary>
internal static class ProductMergeDescription
{
    private static readonly (WallProductFields Field, string Label, Func<HoldProduct, string> Value)[] Fields =
    [
        (WallProductFields.BuyUrl, "Buy link", p => p.BuyUrl ?? "none"),
        (WallProductFields.Image, "Picture", p => $"the one of {p.Name}"),
        (WallProductFields.Mounts, "Ways to mount", p => string.Join(" or ", HoldMountNames.Of(p.Mounts) ?? [])),
        (WallProductFields.SetMembers, "Set", p => string.Join(", ", (p.SetMembers ?? []).Select(m => m.Name))),
        (WallProductFields.Prices, "Prices", p => string.Join(", ", (p.Prices ?? []).Select(Price))),
    ];

    public static IReadOnlyList<ProductMergeDifference> Differences(HoldProduct from, HoldProduct into)
    {
        var differ = WallProductValues.Differences(from, into);
        return [.. Fields.Where(f => differ.HasFlag(f.Field))
            .Select(f => new ProductMergeDifference(f.Field, f.Label, f.Value(into), f.Value(from)))];
    }

    public static async Task<List<string>> NotesAsync(BlocwerkDbContext db, HoldProduct from, HoldProduct into)
    {
        List<string> notes = [];
        if (from.ProposalApproval == HoldApproval.Waiting)
        {
            notes.Add($"A change of {from.Name} that waits for approval is dropped.");
        }

        var both = await db.WallHoldProducts.AsNoTracking().Where(o => o.ProductId == from.Id)
            .CountAsync(o => db.WallHoldProducts.Any(k => k.ProductId == into.Id && k.WallId == o.WallId));
        if (both > 0)
        {
            notes.Add($"{Walls(both)} changed both products: where the two differ, the change of {into.Name} stays.");
        }

        return notes;
    }

    public static string Walls(int count) => count == 1 ? "1 wall" : $"{count} walls";

    private static string Price(HoldPrice p) => $"{p.Amount.ToString("0.00", CultureInfo.InvariantCulture)} {p.Currency}";
}
