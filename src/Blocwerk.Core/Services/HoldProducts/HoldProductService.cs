// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services.HoldProducts;

/// <inheritdoc />
public sealed partial class HoldProductService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUserService,
    IKioskContext kioskContext,
    ILogger<HoldProductService> logger) : IHoldProductService
{
    private const string ChangedMeanwhileMessage = "Somebody else added that name at the same time. Try again.";

    public async Task<IReadOnlyList<HoldManufacturerView>> ListManufacturersAsync()
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();
        return await HoldManufacturerQueries.ViewsAsync(db, await ViewerAsync(db));
    }

    public async Task<IReadOnlyList<HoldProductView>> ListProductsAsync(Guid manufacturerId)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();
        var viewer = await ViewerAsync(db);
        var me = viewer.UserId == Guid.Empty ? (Guid?)null : viewer.UserId;

        // Offered: approved ones, and the reader's own waiting or rejected ones (an app admin is offered all).
        return await HoldProductQueries.ViewsAsync(
            db,
            q => q.Where(p => p.ManufacturerId == manufacturerId
                && (viewer.IsAppAdmin || p.Approval == HoldApproval.Approved || p.CreatedByUserId == me)),
            viewer);
    }

    public async Task<HoldProductView?> GetAsync(Guid productId)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();
        return await HoldProductQueries.ViewAsync(db, productId, await ViewerAsync(db));
    }

    public async Task<HoldProductView> EnsureAsync(Guid wallId, string manufacturer, string product)
    {
        var manufacturerName = HoldProductNames.Checked(manufacturer, HoldManufacturer.NameMaxLength, "manufacturer");
        var productName = HoldProductNames.Checked(product, HoldProduct.NameMaxLength, "product");
        try
        {
            return await HoldProductRaces.RetryableAsync(() => TryEnsureAsync(wallId, manufacturerName, productName));
        }
        catch (DbUpdateException ex) when (DatabaseErrors.IsUniqueViolation(ex))
        {
            // Someone else typed the same new name just now: theirs is the one to use.
            try
            {
                return await TryEnsureAsync(wallId, manufacturerName, productName);
            }
            catch (DbUpdateException again) when (DatabaseErrors.IsUniqueViolation(again))
            {
                throw new UserFacingException(ChangedMeanwhileMessage);
            }
        }
    }

    private async Task<HoldProductView> TryEnsureAsync(Guid wallId, string manufacturerName, string productName)
    {
        KioskGuard.EnsureNotKiosk(kioskContext, "Adding a hold product");
        var user = await currentUserService.GetCurrentUserAsync();
        await using var db = await dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        await WallAdminGuard.EnsureWallEditorAsync(db, wallId, user.Id, CancellationToken.None);

        // The manufacturer is locked and read again before a product is added under it, so a merge running at the same
        // time cannot leave the new product under the manufacturer it just merged away (HoldProductLocks).
        await using var transaction = await db.Database.BeginTransactionAsync();
        var admin = await AppAdminGuard.IsAppAdminAsync(db, user.Id, CancellationToken.None);
        var maker = await LiveManufacturerAsync(db, manufacturerName)
            ?? db.HoldManufacturers.Add(new HoldManufacturer
            {
                Name = manufacturerName, CreatedByUserId = user.Id, Approval = HoldProductEdits.ForNew(admin),
            }).Entity;

        var productKey = HoldMatchKey.Of(productName);
        var product = await db.HoldProducts.FirstOrDefaultAsync(p =>
            p.ManufacturerId == maker.Id && p.MergedIntoId == null && p.MatchKey == productKey);
        if (product is null)
        {
            product = new HoldProduct
            {
                ManufacturerId = maker.Id, Name = productName, CreatedByUserId = user.Id, Approval = HoldProductEdits.ForNew(admin),
                CreatedOnWallId = wallId,
            };
            db.HoldProducts.Add(product);
            await db.SaveChangesAsync();
            logger.LogInformation("Hold product {ProductId} from manufacturer {ManufacturerId} added by {UserId}", product.Id, maker.Id, user.Id);
        }

        await transaction.CommitAsync();
        return (await HoldProductQueries.ViewAsync(db, product.Id, new HoldProductViewer(user.Id, admin)))!;
    }

    /// <summary>The live manufacturer of that name, locked, following a merge that committed meanwhile; null for none.</summary>
    private static async Task<HoldManufacturer?> LiveManufacturerAsync(BlocwerkDbContext db, string name)
    {
        var key = HoldMatchKey.Of(name);
        var id = await db.HoldManufacturers.Where(m => m.MergedIntoId == null && m.MatchKey == key).Select(m => (Guid?)m.Id).FirstOrDefaultAsync();
        var seen = new HashSet<Guid>();
        while (id is { } current && seen.Add(current))
        {
            await HoldProductLocks.ManufacturersAsync(db, [current]);
            var row = await db.HoldManufacturers.SingleAsync(m => m.Id == current);
            await db.Entry(row).ReloadAsync();
            if (row.MergedIntoId is null)
            {
                return row;
            }

            id = row.MergedIntoId;
        }

        return null;
    }
}
