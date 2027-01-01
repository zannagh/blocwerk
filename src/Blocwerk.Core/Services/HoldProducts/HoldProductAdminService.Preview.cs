// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>What a merge would take away, found by running it and rolling it back, so the numbers are the real ones.</summary>
public sealed partial class HoldProductAdminService
{
    public Task<ProductMergePreview> PreviewProductMergeAsync(
        Guid fromId, Guid intoId, WallProductFields takeFromMerged = WallProductFields.None) =>
        DryRunAsync(async db => (await ApplyProductMergeAsync(db, fromId, intoId, takeFromMerged)).Preview);

    public Task<ProductMergePreview> PreviewManufacturerMergeAsync(Guid fromId, Guid intoId) =>
        DryRunAsync(async db => (await ApplyManufacturerMergeAsync(db, fromId, intoId)).Preview);

    // The merge itself and what it does, for the preview (rolled back) and the confirm (compared, then committed).
    private static async Task<(ProductMergePreview Preview, MergeOutcome Outcome)> ApplyProductMergeAsync(
        BlocwerkDbContext db, Guid fromId, Guid intoId, WallProductFields take)
    {
        await HoldProductLocks.ProductsAsync(db, [fromId, intoId]);
        var (from, into) = await PairAsync(db.HoldProducts, fromId, intoId, "product");
        var state = State([from, into]);
        var differences = ProductMergeDescription.Differences(from, into);
        var notes = await ProductMergeDescription.NotesAsync(db, from, into);
        var walls = await HoldWallsAsync(db, [from.Id]);
        var outcome = await HoldProductMerge.ProductAsync(db, from, into, take);
        var preview = new ProductMergePreview(differences, outcome.Moved, walls, outcome.Lost, outcome.LostWalls.Count, WithShapes(notes, outcome));
        return (preview with { Seen = Fingerprint(preview, state) }, outcome);
    }

    private static async Task<(ProductMergePreview Preview, MergeOutcome Outcome)> ApplyManufacturerMergeAsync(
        BlocwerkDbContext db, Guid fromId, Guid intoId)
    {
        await HoldProductLocks.ManufacturersAsync(db, [fromId, intoId]);
        await HoldProductLocks.ProductsOfManufacturersAsync(db, [fromId, intoId]);
        var (from, into) = await PairAsync(db.HoldManufacturers, fromId, intoId, "manufacturer");
        var state = State(await db.HoldProducts.Where(p => p.ManufacturerId == from.Id || p.ManufacturerId == into.Id).ToListAsync());
        var (twins, notes) = await TwinNotesAsync(db, from, into);
        var walls = await HoldWallsAsync(db, twins);
        var outcome = await HoldProductMerge.ManufacturerAsync(db, from, into);
        var preview = new ProductMergePreview([], outcome.Moved, walls, outcome.Lost, outcome.LostWalls.Count, WithShapes(notes, outcome));
        return (preview with { Seen = Fingerprint(preview, state) }, outcome);
    }

    // A shape with no hold of the kept product left for it, or whose hold has one already.
    private static IReadOnlyList<string> WithShapes(IReadOnlyList<string> notes, MergeOutcome outcome) => outcome.ShapesLost switch
    {
        0 => notes,
        1 => [.. notes, "1 3D shape goes: the kept product has no free place for it."],
        var n => [.. notes, $"{n} 3D shapes go: the kept product has no free place for them."],
    };

    // Read before the merge writes into the tracked rows.
    private static string State(IEnumerable<HoldProduct> products) => JsonSerializer.Serialize(products.OrderBy(p => p.Id).Select(p => new
    {
        p.Id, p.Name, p.BuyUrl, p.ImageSha256, p.Mounts, p.SetMembers, p.Prices, p.ProposalApproval, p.ProposedName, p.ProposedBuyUrl, p.ProposedImageSha256,
    }));

    private static string Fingerprint(ProductMergePreview preview, string state) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(state + JsonSerializer.Serialize(preview))));

    private static void EnsureSeen(string? seen, ProductMergePreview now)
    {
        if (seen is not null && seen != now.Seen)
        {
            throw new HoldMergeChangedException();
        }
    }

    // Products both makers have become one: the kept maker's says what stays.
    private static async Task<(List<Guid> Twins, List<string> Notes)> TwinNotesAsync(BlocwerkDbContext db, HoldManufacturer from, HoldManufacturer into)
    {
        var moving = await db.HoldProducts.Where(p => p.ManufacturerId == from.Id && p.MergedIntoId == null).ToListAsync();
        var targets = await db.HoldProducts.Where(p => p.ManufacturerId == into.Id && p.MergedIntoId == null).ToListAsync();
        List<Guid> twins = [];
        List<string> notes = [];
        foreach (var product in moving)
        {
            if (targets.FirstOrDefault(t => t.MatchKey == product.MatchKey) is not { } twin)
            {
                continue;
            }

            twins.Add(product.Id);
            var dropped = ProductMergeDescription.Differences(product, twin).Select(d => $"{d.Label.ToLowerInvariant()} ({d.Goes})").ToList();
            if (dropped.Count > 0)
            {
                notes.Add($"{product.Name}: {from.Name}'s {string.Join(", ", dropped)} go.");
            }

            notes.AddRange(await ProductMergeDescription.NotesAsync(db, product, twin));
        }

        return (twins, notes);
    }

    private static Task<int> HoldWallsAsync(BlocwerkDbContext db, List<Guid> products) =>
        db.Holds.Where(h => h.HoldProductId != null && products.Contains(h.HoldProductId.Value)).Select(h => h.WallId).Distinct().CountAsync();

    private async Task<ProductMergePreview> DryRunAsync(Func<BlocwerkDbContext, Task<ProductMergePreview>> merge)
    {
        await using var db = await AdminContextAsync();
        try
        {
            await HoldProductFeed.RunAsync<bool>(db, async () => throw new MergeDryRunException(await merge(db)), logger);
        }
        catch (MergeDryRunException done)
        {
            return done.Preview;
        }

        throw new InvalidOperationException("A merge preview ran without ending.");
    }
}
