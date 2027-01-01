// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Assets.Resolution;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services.HoldProducts;

/// <inheritdoc />
public sealed partial class WallHoldProductService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUserService,
    IKioskContext kioskContext,
    ILogger<WallHoldProductService> logger,
    IKioskKeyValidator? kioskKeys = null,
    PublicOnlyDbContextFactory? publicReads = null,
    Shapes.HoldModelFiles? modelFiles = null) : IWallHoldProductService
{
    private const string Gone = "That product no longer exists.";

    public async Task<HoldProductView?> GetAsync(Guid wallId, Guid productId, string? shareToken = null)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();
        return await AccessAsync(db, wallId, shareToken) == AssetAccess.None
            ? null
            : await HoldProductQueries.ViewAsync(db, productId, HoldProductViewer.Public, wallId: wallId);
    }

    public Task<HoldProductView> UpdateAsync(
        Guid wallId, Guid productId, WallProductEdit edit, WallProductVersion? read, int confirmedLosses = 0) =>
        WriteAsync(wallId, productId, read, async (db, shared, own) =>
        {
            var before = SetOf(own, shared);
            var stored = WallProductState.Of(own);
            WallProductWriter.Apply(own, shared, edit);
            if (stored.SameAs(own))
            {
                return false;
            }

            var losses = await HoldSetLosses.CountAsync(db, shared.Id, [wallId], before, SetOf(own, shared));
            HoldSetLosses.EnsureConfirmed(losses, confirmedLosses);
            return true;
        });

    public async Task<int> CountLossesOfResetAsync(Guid wallId, Guid productId)
    {
        var (db, userId) = await EditorContextAsync(wallId);
        await using (db)
        {
            var shared = await ProductAsync(db, userId, productId);
            var own = await db.WallHoldProducts.AsNoTracking().FirstOrDefaultAsync(o => o.WallId == wallId && o.ProductId == shared.Id);
            return own is null ? 0 : await HoldSetLosses.CountAsync(db, shared.Id, [wallId], SetOf(own, shared), shared.SetMembers);
        }
    }

    public Task<HoldProductView> ResetAsync(Guid wallId, Guid productId, WallProductVersion? read, int confirmedLosses = 0) =>
        WriteAsync(wallId, productId, read, async (db, shared, own) =>
        {
            var losses = await HoldSetLosses.CountAsync(db, shared.Id, [wallId], SetOf(own, shared), shared.SetMembers);
            HoldSetLosses.EnsureConfirmed(losses, confirmedLosses);
            var had = own.Changed != WallProductFields.None;
            own.Changed = WallProductFields.None;
            return had;
        });

    private static List<HoldSetMember>? SetOf(WallHoldProduct own, HoldProduct shared) =>
        own.Changed.HasFlag(WallProductFields.SetMembers) ? own.SetMembers : shared.SetMembers;

    // One wall version per wall and product: read, changed by `change` (false: nothing to write) and saved with the
    // wall's resync. A version that changes nothing any more is removed.
    private async Task<HoldProductView> WriteAsync(
        Guid wallId, Guid productId, WallProductVersion? read, Func<BlocwerkDbContext, HoldProduct, WallHoldProduct, Task<bool>> change)
    {
        var (db, userId) = await EditorContextAsync(wallId);
        await using var context = db;
        var id = (await ProductAsync(db, userId, productId)).Id;
        await Shapes.HoldModelUpkeep.ForgettingAsync(db, modelFiles, [id], () => HoldProductRaces.RetryableAsync(() => HoldProductFeed.RunAsync(db, async () =>
        {
            await HoldProductLocks.ProductsAsync(db, [id]);
            var shared = await LockedProductAsync(db, id);
            var own = await db.WallHoldProducts.FirstOrDefaultAsync(o => o.WallId == wallId && o.ProductId == id);
            EnsureAsRead(own, read);
            var added = own is null;
            own ??= new WallHoldProduct { WallId = wallId, ProductId = id };
            if (!await change(db, shared, own))
            {
                return (false, (IReadOnlyCollection<Guid>)[]);
            }

            (own.ChangedByUserId, own.UpdatedAt, own.InQueue) = (userId, DateTimeOffset.UtcNow, true);
            own.Version++;
            if (own.Changed != WallProductFields.None && added)
            {
                db.WallHoldProducts.Add(own);
            }
            else if (own.Changed == WallProductFields.None && !added)
            {
                db.WallHoldProducts.Remove(own);
            }

            await db.SaveChangesAsync();
            await Shapes.HoldModelUpkeep.PruneAsync(db, id);
            logger.LogInformation("Hold product {ProductId} changed for wall {WallId} by {UserId}", id, wallId, userId);
            return (true, [wallId]);
        }, logger)));
        return (await HoldProductQueries.ViewAsync(db, id, HoldProductViewer.Public, wallId: wallId))!;
    }

    // Read under the lock: a merge or an admin's change that finished just before is seen, not written over.
    private static async Task<HoldProduct> LockedProductAsync(BlocwerkDbContext db, Guid id)
    {
        var product = await db.HoldProducts.AsNoTracking().SingleAsync(p => p.Id == id);
        return product.MergedIntoId is null
            ? product
            : throw new UserFacingException("That product was just merged into another one. Reload the page.");
    }

    private static void EnsureAsRead(WallHoldProduct? own, WallProductVersion? read)
    {
        if ((own is null ? null : new WallProductVersion(own.Id, own.Version)) != read)
        {
            throw new WallProductChangedException();
        }
    }

    private async Task<(BlocwerkDbContext Db, Guid UserId)> EditorContextAsync(Guid wallId)
    {
        KioskGuard.EnsureNotKiosk(kioskContext, "Editing a hold product");
        var user = await currentUserService.GetCurrentUserAsync();
        var db = await dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        try
        {
            await WallAdminGuard.EnsureWallEditorAsync(db, wallId, user.Id, CancellationToken.None);
            return (db, user.Id);
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }

    // A waiting or rejected product of somebody else is only the wall's business when it is already there: otherwise
    // knowing its id would be enough to read its hidden link through a wall version.
    private async Task<HoldProduct> ProductAsync(BlocwerkDbContext db, Guid userId, Guid productId)
    {
        var id = await HoldProductQueries.ResolveAsync(db, productId) ?? throw new UserFacingException(Gone);
        var product = await db.HoldProducts.AsNoTracking().SingleAsync(p => p.Id == id);
        if (product.Approval == HoldApproval.Approved || product.CreatedByUserId == userId
            || await AppAdminGuard.IsAppAdminAsync(db, userId, CancellationToken.None))
        {
            return product;
        }

        var readable = await db.Walls.Select(w => w.Id).ToListAsync();
        var here = await HoldProductQueries.WallsShowingAsync(db, [id]);
        return here.Intersect(readable).Any() || (product.CreatedOnWallId is { } made && readable.Contains(made))
            ? product
            : throw new UserFacingException(Gone);
    }
}
