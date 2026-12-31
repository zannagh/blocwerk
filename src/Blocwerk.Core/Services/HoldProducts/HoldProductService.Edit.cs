// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Moderation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>Editing a shared product: who may (HoldProductRights) and where the edit lands (HoldProductEdits).</summary>
public sealed partial class HoldProductService
{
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
        var checkedName = HoldProductNames.Checked(name, HoldProduct.NameMaxLength, "product", checkWords: false);
        var url = HoldProductNames.CheckedUrl(buyUrl);
        return EditAsync(productId, async (db, row, admin) =>
        {
            ProhibitedWordList.EnsureAllowedChange(checkedName, row.Name);
            var key = HoldMatchKey.Of(checkedName);
            var taken = await db.HoldProducts.AnyAsync(p =>
                p.Id != row.Id && p.ManufacturerId == row.ManufacturerId && p.MergedIntoId == null && p.MatchKey == key);
            if (taken)
            {
                throw new UserFacingException($"This manufacturer already has a product called {checkedName}. An app admin can merge the two.");
            }

            HoldProductEdits.Details(row, admin, checkedName, url);
        });
    }

    public Task<HoldProductView> SetImageAsync(Guid productId, byte[]? image)
    {
        var (stored, contentType) = image is null ? (null, null) : ((byte[]?, string?))HoldProductImage.Clean(image);
        return EditAsync(productId, (_, row, admin) =>
        {
            HoldProductEdits.Picture(row, admin, stored, contentType);
            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Reads the product, decides where the edit lands (<see cref="HoldProductEdits"/>) and saves. The approval, the
    /// proposal's state and the merge are the row's concurrency tokens: when any of them changed between the read and the
    /// save, the save does not land and the edit is decided again on a fresh read. So a creator's edit of a product that
    /// was just approved becomes a proposal; an edit of a proposal an admin just decided opens a new one; two edits that
    /// both open a proposal keep each other's changes; and an edit of a product merged meanwhile goes to the product it
    /// became (or is refused when the editor may not change that one).
    /// </summary>
    private async Task<HoldProductView> EditAsync(Guid productId, Func<BlocwerkDbContext, HoldProduct, bool, Task> change)
    {
        KioskGuard.EnsureNotKiosk(kioskContext, "Editing a hold product");
        var user = await currentUserService.GetCurrentUserAsync();

        // The last attempt's clash (or a deadlock) becomes "Try again"; the ones before it are decided again here.
        return await HoldProductRaces.RetryableAsync(async () =>
        {
            for (var attempt = 1; ; attempt++)
            {
                await using var db = await dbContextFactory.CreateDbContextAsync();
                db.CurrentUserId = user.Id;
                try
                {
                    return await EditOnceAsync(db, user.Id, productId, change);
                }
                catch (DbUpdateConcurrencyException) when (attempt < 3)
                {
                    logger.LogInformation("Hold product {ProductId} changed during an edit by {UserId}; deciding again", productId, user.Id);
                }
            }
        });
    }

    private async Task<HoldProductView> EditOnceAsync(
        BlocwerkDbContext db, Guid userId, Guid productId, Func<BlocwerkDbContext, HoldProduct, bool, Task> change)
    {
        var current = await HoldProductQueries.ResolveAsync(db, productId) ?? throw new UserFacingException("That product no longer exists.");
        var row = await db.HoldProducts.SingleAsync(p => p.Id == current);
        await HoldProductRights.EnsureCanEditAsync(db, row, userId);
        var admin = await AppAdminGuard.IsAppAdminAsync(db, userId, CancellationToken.None);

        await change(db, row, admin);
        row.UpdatedAt = DateTimeOffset.UtcNow;
        var walls = await HoldProductQueries.WallsShowingAsync(db, [row.Id]);
        await HoldProductFeed.RunAsync(db, async () =>
        {
            await db.SaveChangesAsync();
            await HoldProductWallMerge.PruneAsync(db, row);
            return (true, (IReadOnlyCollection<Guid>)walls);
        }, logger);
        logger.LogInformation("Hold product {ProductId} edited by {UserId} (app admin: {Admin})", row.Id, userId, admin);
        return (await HoldProductQueries.ViewAsync(db, row.Id, new HoldProductViewer(userId, admin)))!;
    }

    /// <summary>The reader, for the approval rules: nobody on a kiosk or without a sign-in (a share link).</summary>
    private async Task<HoldProductViewer> ViewerAsync(BlocwerkDbContext db)
    {
        if (kioskContext.IsKiosk)
        {
            return HoldProductViewer.Public;
        }

        try
        {
            var user = await currentUserService.GetCurrentUserAsync();
            return new HoldProductViewer(user.Id, await AppAdminGuard.IsAppAdminAsync(db, user.Id, CancellationToken.None));
        }
        catch (UnauthorizedAccessException)
        {
            return HoldProductViewer.Public;
        }
    }
}
