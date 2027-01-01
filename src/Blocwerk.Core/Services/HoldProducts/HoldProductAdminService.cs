// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Moderation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services.HoldProducts;

/// <inheritdoc />
public sealed partial class HoldProductAdminService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUserService,
    IKioskContext kioskContext,
    ILogger<HoldProductAdminService> logger,
    Shapes.HoldModelFiles? modelFiles = null) : IHoldProductAdminService
{
    public async Task<IReadOnlyList<(HoldManufacturerView A, HoldManufacturerView B)>> LikelyDuplicatesAsync()
    {
        await using var db = await AdminContextAsync();
        var views = await HoldManufacturerQueries.ViewsAsync(db);
        var keyed = views.Select(v => (View: v, Key: HoldMatchKey.Of(v.Name))).ToList();
        var pairs = new List<(HoldManufacturerView, HoldManufacturerView)>();
        for (var i = 0; i < keyed.Count; i++)
        {
            for (var j = i + 1; j < keyed.Count; j++)
            {
                if (HoldManufacturerQueries.LookAlike(keyed[i].Key, keyed[j].Key))
                {
                    pairs.Add((keyed[i].View, keyed[j].View));
                }
            }
        }

        return pairs;
    }

    public async Task RenameManufacturerAsync(Guid manufacturerId, string name)
    {
        var checkedName = HoldProductNames.Checked(name, HoldManufacturer.NameMaxLength, "manufacturer", checkWords: false);
        await using var db = await AdminContextAsync();
        var row = await db.HoldManufacturers.SingleOrDefaultAsync(m => m.Id == manufacturerId && m.MergedIntoId == null)
            ?? throw new UserFacingException("That manufacturer no longer exists.");
        ProhibitedWordList.EnsureAllowedChange(checkedName, row.Name);
        var key = HoldMatchKey.Of(checkedName);
        if (await db.HoldManufacturers.AnyAsync(m => m.Id != row.Id && m.MergedIntoId == null && m.MatchKey == key))
        {
            throw new UserFacingException($"There is already a manufacturer called {checkedName}. Merge the two instead.");
        }

        row.Name = checkedName;
        var products = await db.HoldProducts.Where(p => p.ManufacturerId == row.Id).Select(p => p.Id).ToListAsync();
        await HoldProductFeed.SaveWithResyncAsync(db, products, () => db.SaveChangesAsync(), logger);
        logger.LogInformation("Hold manufacturer {ManufacturerId} renamed by {UserId}", row.Id, db.CurrentUserId);
    }

    // Each merge locks its rows, then checks that neither side is merged, then writes, all in one transaction: two merges
    // at once (A into B and B into A, or A into B and B into C) cannot both pass the check (HoldProductLocks).
    public async Task<int> MergeManufacturersAsync(Guid fromId, Guid intoId, int confirmedLosses = 0, string? seen = null)
    {
        await using var db = await AdminContextAsync();
        var ofBoth = await db.HoldProducts.Where(p => p.ManufacturerId == fromId || p.ManufacturerId == intoId).Select(p => p.Id).ToListAsync();
        var moved = await Shapes.HoldModelUpkeep.ForgettingAsync(db, modelFiles, ofBoth, () => RefusingRacesAsync(() => HoldProductFeed.RunAsync(db, async () =>
        {
            await HoldProductLocks.ManufacturersAsync(db, [fromId, intoId]);
            await HoldProductLocks.ProductsOfManufacturersAsync(db, [fromId, intoId]);
            var products = await db.HoldProducts.Where(p => p.ManufacturerId == fromId || p.ManufacturerId == intoId).Select(p => p.Id).ToListAsync();
            var walls = await HoldProductQueries.WallsShowingAsync(db, products);
            var (preview, outcome) = await ApplyManufacturerMergeAsync(db, fromId, intoId);
            EnsureSeen(seen, preview);
            HoldSetLosses.EnsureConfirmed(outcome.Lost, confirmedLosses);
            await db.SaveChangesAsync();
            return (outcome.Moved, walls);
        }, logger)));
        logger.LogInformation("Hold manufacturer {From} merged into {Into} by {UserId}, {Holds} holds moved", fromId, intoId, db.CurrentUserId, moved);
        return moved;
    }

    public async Task<WallProductFields> MergeDifferencesAsync(Guid fromId, Guid intoId)
    {
        await using var db = await AdminContextAsync();
        var (from, into) = await PairAsync(db.HoldProducts, fromId, intoId, "product");
        return WallProductValues.Differences(from, into);
    }

    public async Task<int> MergeProductsAsync(
        Guid fromId, Guid intoId, WallProductFields takeFromMerged = WallProductFields.None, int confirmedLosses = 0, string? seen = null)
    {
        await using var db = await AdminContextAsync();
        var moved = await Shapes.HoldModelUpkeep.ForgettingAsync(db, modelFiles, [fromId, intoId], () => RefusingRacesAsync(() => HoldProductFeed.RunAsync(db, async () =>
        {
            await HoldProductLocks.ProductsAsync(db, [fromId, intoId]);
            var walls = await HoldProductQueries.WallsShowingAsync(db, [fromId, intoId]);
            var (preview, outcome) = await ApplyProductMergeAsync(db, fromId, intoId, takeFromMerged);
            EnsureSeen(seen, preview);
            HoldSetLosses.EnsureConfirmed(outcome.Lost, confirmedLosses);
            await db.SaveChangesAsync();
            return (outcome.Moved, walls);
        }, logger)));
        logger.LogInformation("Hold product {From} merged into {Into} by {UserId}, {Holds} holds moved", fromId, intoId, db.CurrentUserId, moved);
        return moved;
    }

    // A product added under the target with the same name while the merge ran hits the unique index: the merge is
    // rolled back and the admin is told to run it again (it then merges that product too).
    private static async Task<int> RefusingRacesAsync(Func<Task<int>> merge)
    {
        try
        {
            return await HoldProductRaces.RetryableAsync(merge);
        }
        catch (DbUpdateException ex) when (DatabaseErrors.IsUniqueViolation(ex))
        {
            throw new UserFacingException("Somebody added a product with the same name while this merge ran. Merge again.");
        }
    }

    private static async Task<(T From, T Into)> PairAsync<T>(DbSet<T> set, Guid fromId, Guid intoId, string what)
        where T : class
    {
        if (fromId == intoId)
        {
            throw new UserFacingException($"Pick two different {what}s to merge.");
        }

        var from = await set.FindAsync(fromId);
        var into = await set.FindAsync(intoId);
        if (from is null || into is null || Merged(from) || Merged(into))
        {
            throw new UserFacingException($"That {what} was merged or no longer exists. Reload the page.");
        }

        // Merging into one that isn't approved would hide the merged one's holds, products and picture from everyone.
        if (Waiting(into) is { } name)
        {
            throw new UserFacingException($"Approve {name} first: only an approved {what} can be merged into.");
        }

        return (from, into);
    }

    private static string? Waiting(object row) => row switch
    {
        HoldManufacturer { Approval: not Enums.HoldApproval.Approved } m => m.Name,
        HoldProduct { Approval: not Enums.HoldApproval.Approved } p => p.Name,
        _ => null,
    };

    private static bool Merged(object row) => row switch
    {
        HoldManufacturer m => m.MergedIntoId is not null,
        HoldProduct p => p.MergedIntoId is not null,
        _ => false,
    };

    private async Task<BlocwerkDbContext> AdminContextAsync()
    {
        KioskGuard.EnsureNotKiosk(kioskContext, "Managing hold products");
        var user = await currentUserService.GetCurrentUserAsync();
        var db = await dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        try
        {
            await AppAdminGuard.EnsureAppAdminAsync(db, user.Id, CancellationToken.None);
            return db;
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }
}
