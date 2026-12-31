// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>An app admin's direct edit of the shared data.</summary>
public sealed partial class HoldProductAdminService
{
    public async Task UpdateSharedAsync(Guid productId, SharedProductEdit edit, int confirmedLosses = 0)
    {
        await using var db = await AdminContextAsync();
        await RefusingNameRacesAsync(() => HoldProductFeed.RunAsync(db, async () =>
        {
            await HoldProductLocks.ProductsAsync(db, [productId]);
            var row = await db.HoldProducts.SingleOrDefaultAsync(p => p.Id == productId && p.MergedIntoId == null)
                ?? throw new UserFacingException("That product was merged or no longer exists. Reload the page.");
            await ApplySharedAsync(db, row, edit, confirmedLosses);
            var walls = await HoldProductQueries.WallsShowingAsync(db, [productId]);
            row.UpdatedAt = DateTimeOffset.UtcNow;
            var own = await db.WallHoldProducts.Where(o => o.ProductId == productId).ToListAsync();
            HoldProductWallMerge.Prune(db, own, row);
            await db.SaveChangesAsync();
            return (true, walls);
        }, logger));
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

            await EnsureNameFreeAsync(db, row, id, row.Name);
            row.ManufacturerId = id;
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
