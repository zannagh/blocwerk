// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Moderation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>An app admin's direct edit of the shared data.</summary>
public sealed partial class HoldProductAdminService
{
    public async Task UpdateSharedAsync(Guid productId, SharedProductEdit edit, int confirmedLosses = 0)
    {
        // Encoded anew before anything is locked or written: a refused picture changes nothing.
        var picture = edit.Image.HasValue && edit.Image.Value is { } typed ? HoldProductImage.Clean(typed) : default((byte[] Image, string ContentType)?);
        await using var db = await AdminContextAsync();
        await Shapes.HoldModelUpkeep.ForgettingAsync(db, modelFiles, [productId], async () =>
        {
            await RefusingNameRacesAsync(() => HoldProductFeed.RunAsync(db, async () =>
        {
            await HoldProductLocks.ProductsAsync(db, [productId]);
            var row = await db.HoldProducts.SingleOrDefaultAsync(p => p.Id == productId && p.MergedIntoId == null)
                ?? throw new UserFacingException("That product was merged or no longer exists. Reload the page.");
            await EnsureAsReadAsync(db, row.Id, edit.Read);
            await ApplySharedAsync(db, row, edit, confirmedLosses);
            await ApplyDetailsAsync(db, row, edit);
            if (edit.Image.HasValue)
            {
                HoldProductEdits.Picture(row, admin: true, picture?.Image, picture?.ContentType);
            }

            var walls = await HoldProductQueries.WallsShowingAsync(db, [productId]);
            row.UpdatedAt = DateTimeOffset.UtcNow;
            var own = await db.WallHoldProducts.Where(o => o.ProductId == productId).ToListAsync();
            HoldProductWallMerge.Prune(db, own, row);
            await db.SaveChangesAsync();
            await Shapes.HoldModelUpkeep.PruneAsync(db, productId);
            return (true, walls);
        }, logger));
            return true;
        });
        logger.LogInformation("Shared data of hold product {ProductId} changed by {UserId}", productId, db.CurrentUserId);
    }

    private static async Task ApplySharedAsync(BlocwerkDbContext db, HoldProduct row, SharedProductEdit edit, int confirmedLosses)
    {
        if (edit.Mounts.HasValue)
        {
            row.Mounts = HoldProductChecks.Mounts(edit.Mounts.Value);
        }

        if (edit.SetMembers.HasValue)
        {
            var members = HoldProductChecks.Members(edit.SetMembers.Value, row.SetMembers ?? []);
            var walls = await HoldSetLosses.SharedSetWallsAsync(db, row.Id);
            var lost = await HoldSetLosses.CountAsync(db, row.Id, walls, row.SetMembers, members);
            HoldSetLosses.EnsureConfirmed(lost, confirmedLosses);
            row.SetMembers = members;
        }

        if (edit.Prices.HasValue)
        {
            row.Prices = HoldProductChecks.Prices(edit.Prices.Value);
        }

        if (edit.ManufacturerId.HasValue && edit.ManufacturerId.Value != row.ManufacturerId)
        {
            var id = edit.ManufacturerId.Value;
            if (!await db.HoldManufacturers.AnyAsync(m => m.Id == id && m.MergedIntoId == null && m.Approval == HoldApproval.Approved))
            {
                throw new UserFacingException("Pick an approved manufacturer.");
            }

            row.ManufacturerId = id;
        }
    }

    // Read under the lock: a change that finished just before is seen, not written over.
    private static async Task EnsureAsReadAsync(BlocwerkDbContext db, Guid productId, string? read)
    {
        if (read is null)
        {
            return;
        }

        var now = await HoldProductQueries.ViewAsync(db, productId, new HoldProductViewer(db.CurrentUserId, true));
        if (now is null || SharedProductVersion.Of(now) != read)
        {
            throw new SharedProductChangedException();
        }
    }

    // Name, link and maker together: the name has to be free at the manufacturer the product ends up at.
    private static async Task ApplyDetailsAsync(BlocwerkDbContext db, HoldProduct row, SharedProductEdit edit)
    {
        var name = edit.Name.HasValue
            ? HoldProductNames.Checked(edit.Name.Value!, HoldProduct.NameMaxLength, "product", checkWords: false)
            : row.Name;
        var url = edit.BuyUrl.HasValue ? HoldProductNames.CheckedUrl(edit.BuyUrl.Value) : row.BuyUrl;
        ProhibitedWordList.EnsureAllowedChange(name, row.Name);
        var moved = db.Entry(row).Property(p => p.ManufacturerId).IsModified;
        if (moved || HoldMatchKey.Of(name) != row.MatchKey)
        {
            await EnsureNameFreeAsync(db, row, row.ManufacturerId, name);
        }

        if (edit.Name.HasValue || edit.BuyUrl.HasValue)
        {
            HoldProductEdits.Details(row, admin: true, name, url);
        }
    }

    private static async Task EnsureNameFreeAsync(BlocwerkDbContext db, HoldProduct row, Guid manufacturerId, string name)
    {
        var key = HoldMatchKey.Of(name);
        if (await db.HoldProducts.AnyAsync(p => p.Id != row.Id && p.ManufacturerId == manufacturerId && p.MergedIntoId == null && p.MatchKey == key))
        {
            throw new UserFacingException($"That manufacturer already has a product called {name}. Merge the two instead.");
        }
    }

    private static async Task RefusingNameRacesAsync(Func<Task<bool>> write)
    {
        try
        {
            await HoldProductRaces.RetryableAsync(write);
        }
        catch (DbUpdateException ex) when (DatabaseErrors.IsUniqueViolation(ex))
        {
            throw new UserFacingException("Somebody added a product with that name just now. Look again.");
        }
    }
}
