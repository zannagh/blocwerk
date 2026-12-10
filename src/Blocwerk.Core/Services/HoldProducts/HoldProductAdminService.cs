// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services.HoldProducts;

/// <inheritdoc />
public sealed class HoldProductAdminService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUserService,
    IKioskContext kioskContext,
    ILogger<HoldProductAdminService> logger) : IHoldProductAdminService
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
        var checkedName = HoldProductNames.Checked(name, HoldManufacturer.NameMaxLength, "manufacturer");
        await using var db = await AdminContextAsync();
        var row = await db.HoldManufacturers.SingleOrDefaultAsync(m => m.Id == manufacturerId && m.MergedIntoId == null)
            ?? throw new UserFacingException("That manufacturer no longer exists.");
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

    public async Task<int> MergeManufacturersAsync(Guid fromId, Guid intoId)
    {
        await using var db = await AdminContextAsync();
        var (from, into) = await PairAsync(db.HoldManufacturers, fromId, intoId, "manufacturer");
        var products = await db.HoldProducts.Where(p => p.ManufacturerId == from.Id || p.ManufacturerId == into.Id).Select(p => p.Id).ToListAsync();
        var moved = 0;
        await HoldProductFeed.SaveWithResyncAsync(db, products, async () =>
        {
            moved = await HoldProductMerge.ManufacturerAsync(db, from, into);
            await db.SaveChangesAsync();
        }, logger);
        logger.LogInformation("Hold manufacturer {From} merged into {Into} by {UserId}, {Holds} holds moved", from.Id, into.Id, db.CurrentUserId, moved);
        return moved;
    }

    public async Task<int> MergeProductsAsync(Guid fromId, Guid intoId)
    {
        await using var db = await AdminContextAsync();
        var (from, into) = await PairAsync(db.HoldProducts, fromId, intoId, "product");
        var moved = 0;
        await HoldProductFeed.SaveWithResyncAsync(db, [from.Id, into.Id], async () =>
        {
            moved = await HoldProductMerge.ProductAsync(db, from, into);
            await db.SaveChangesAsync();
        }, logger);
        logger.LogInformation("Hold product {From} merged into {Into} by {UserId}, {Holds} holds moved", from.Id, into.Id, db.CurrentUserId, moved);
        return moved;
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

        return (from, into);
    }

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
