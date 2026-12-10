// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services.HoldProducts;

/// <inheritdoc />
public sealed class HoldProductService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUserService,
    IKioskContext kioskContext,
    ILogger<HoldProductService> logger) : IHoldProductService
{
    private const string ChangedMeanwhileMessage = "Somebody else added that name at the same time. Try again.";

    public async Task<IReadOnlyList<HoldManufacturerView>> ListManufacturersAsync()
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();
        return await HoldManufacturerQueries.ViewsAsync(db);
    }

    public async Task<IReadOnlyList<HoldProductView>> ListProductsAsync(Guid manufacturerId)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();
        return await HoldProductQueries.ViewsAsync(db, q => q.Where(p => p.ManufacturerId == manufacturerId));
    }

    public async Task<HoldProductView?> GetAsync(Guid productId)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();
        return await HoldProductQueries.ViewAsync(db, productId);
    }

    public async Task<HoldProductView> EnsureAsync(Guid wallId, string manufacturer, string product)
    {
        var manufacturerName = HoldProductNames.Checked(manufacturer, HoldManufacturer.NameMaxLength, "manufacturer");
        var productName = HoldProductNames.Checked(product, HoldProduct.NameMaxLength, "product");
        try
        {
            return await TryEnsureAsync(wallId, manufacturerName, productName);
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

    public async Task<bool> CanEditAsync(Guid productId)
    {
        if (kioskContext.IsKiosk)
        {
            return false;
        }

        var user = await currentUserService.GetCurrentUserAsync();
        await using var db = await dbContextFactory.CreateDbContextAsync();
        var current = await HoldProductQueries.ResolveAsync(db, productId);
        var row = current is { } id ? await db.HoldProducts.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id) : null;
        return row is not null && await HoldProductRights.CanEditAsync(db, row, user.Id);
    }

    public Task<HoldProductView> UpdateAsync(Guid productId, string name, string? buyUrl)
    {
        var checkedName = HoldProductNames.Checked(name, HoldProduct.NameMaxLength, "product");
        var url = HoldProductNames.CheckedUrl(buyUrl);
        return EditAsync(productId, async (db, row) =>
        {
            var key = HoldMatchKey.Of(checkedName);
            var taken = await db.HoldProducts.AnyAsync(p =>
                p.Id != row.Id && p.ManufacturerId == row.ManufacturerId && p.MergedIntoId == null && p.MatchKey == key);
            if (taken)
            {
                throw new UserFacingException($"This manufacturer already has a product called {checkedName}. An app admin can merge the two.");
            }

            row.Name = checkedName;
            row.BuyUrl = url;
        });
    }

    public Task<HoldProductView> SetImageAsync(Guid productId, byte[]? image)
    {
        var contentType = image is null ? null : HoldProductImage.Check(image);
        return EditAsync(productId, (_, row) =>
        {
            // ImageSha256 is stamped on save (ContentHashColumn), as every served blob is.
            row.Image = image;
            row.ImageContentType = contentType;
            return Task.CompletedTask;
        });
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
        var maker = await LiveManufacturerAsync(db, manufacturerName)
            ?? db.HoldManufacturers.Add(new HoldManufacturer { Name = manufacturerName, CreatedByUserId = user.Id }).Entity;

        var productKey = HoldMatchKey.Of(productName);
        var product = await db.HoldProducts.FirstOrDefaultAsync(p =>
            p.ManufacturerId == maker.Id && p.MergedIntoId == null && p.MatchKey == productKey);
        if (product is null)
        {
            product = new HoldProduct { ManufacturerId = maker.Id, Name = productName, CreatedByUserId = user.Id };
            db.HoldProducts.Add(product);
            await db.SaveChangesAsync();
            logger.LogInformation("Hold product {ProductId} ({Manufacturer} {Product}) added by {UserId}", product.Id, maker.Name, product.Name, user.Id);
        }

        await transaction.CommitAsync();
        return (await HoldProductQueries.ViewAsync(db, product.Id))!;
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

    private async Task<HoldProductView> EditAsync(Guid productId, Func<BlocwerkDbContext, HoldProduct, Task> change)
    {
        KioskGuard.EnsureNotKiosk(kioskContext, "Editing a hold product");
        var user = await currentUserService.GetCurrentUserAsync();
        await using var db = await dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        var current = await HoldProductQueries.ResolveAsync(db, productId) ?? throw new UserFacingException("That product no longer exists.");
        var row = await db.HoldProducts.SingleAsync(p => p.Id == current);
        await HoldProductRights.EnsureCanEditAsync(db, row, user.Id);

        await change(db, row);
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await HoldProductFeed.SaveWithResyncAsync(db, [row.Id], () => db.SaveChangesAsync(), logger);
        logger.LogInformation("Hold product {ProductId} edited by {UserId}", row.Id, user.Id);
        return (await HoldProductQueries.ViewAsync(db, row.Id))!;
    }
}
