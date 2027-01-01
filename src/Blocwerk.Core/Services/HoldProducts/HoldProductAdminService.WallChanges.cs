// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>Walls' own changes: each waits in the queue to be taken over or declined.</summary>
public sealed partial class HoldProductAdminService
{
    // The oldest first: deciding them brings up the next.
    private const int MostChanges = 100;

    private const string NotAsSeen = "That wall's change is not waiting as you saw it any more; look again.";

    /// <summary>
    /// The walls' changes that wait, of the products that do not wait for approval themselves: one of those is one thing
    /// to decide already (<see cref="Waiting"/>).
    /// </summary>
    internal static IQueryable<WallHoldProduct> ChangedOnWalls(BlocwerkDbContext db)
    {
        var waiting = Waiting(db);
        return db.WallHoldProducts.Where(o => o.InQueue
            && db.HoldProducts.Any(p => p.Id == o.ProductId && p.MergedIntoId == null)
            && !waiting.Any(p => p.Id == o.ProductId));
    }

    public async Task<IReadOnlyList<WallProductChange>> WallChangesAsync()
    {
        await using var db = await AdminContextAsync();
        var rows = await db.WallHoldProducts.AsNoTracking().Where(o => o.InQueue).OrderBy(o => o.UpdatedAt).Take(MostChanges)
            .Select(o => new WallHoldProduct
            {
                Id = o.Id, WallId = o.WallId, ProductId = o.ProductId, Changed = o.Changed, Name = o.Name, BuyUrl = o.BuyUrl,
                ImageSha256 = o.ImageSha256, Mounts = o.Mounts, SetMembers = o.SetMembers, Prices = o.Prices,
                ChangedByUserId = o.ChangedByUserId, UpdatedAt = o.UpdatedAt, InQueue = o.InQueue, Version = o.Version,
            })
            .ToListAsync();
        var changes = new List<WallProductChange>();
        foreach (var row in rows)
        {
            var shared = await HoldProductQueries.ViewAsync(db, row.ProductId, Admins);
            var wall = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == row.WallId).Select(w => w.Name).FirstOrDefaultAsync();
            if (shared is null || wall is null)
            {
                continue;
            }

            var by = await db.Users.IgnoreQueryFilters().AsNoTracking()
                .Where(u => u.Id == row.ChangedByUserId).Select(u => u.CustomDisplayName ?? u.DisplayName).FirstOrDefaultAsync();
            changes.Add(new WallProductChange(
                row.WallId, wall, shared, HoldProductOverlay.Apply(shared with { WallImageSha = shared.ImageSha }, row), row.Changed, by,
                new WallProductVersion(row.Id, row.Version)));
        }

        return changes;
    }

    public async Task TakeOverAsync(Guid wallId, Guid productId, WallProductVersion version, int confirmedLosses = 0)
    {
        await using var db = await AdminContextAsync();
        await Shapes.HoldModelUpkeep.ForgettingAsync(db, modelFiles, [productId], async () =>
        {
            await RefusingNameRacesAsync(() => HoldProductFeed.RunAsync(db, async () =>
        {
            var (shared, own) = await LockedChangeAsync(db, wallId, productId, version);
            if (shared.Approval != HoldApproval.Approved)
            {
                throw new UserFacingException($"Approve {shared.Name} first: until then nobody else would see the change.");
            }

            if (own.Changed.HasFlag(WallProductFields.SetMembers))
            {
                var others = await HoldSetLosses.SharedSetWallsAsync(db, productId);
                var lost = await HoldSetLosses.CountAsync(db, productId, others, shared.SetMembers, own.SetMembers);
                HoldSetLosses.EnsureConfirmed(lost, confirmedLosses);
            }

            if (own.Changed.HasFlag(WallProductFields.Name))
            {
                await EnsureNameFreeAsync(db, shared, shared.ManufacturerId, own.Name!);
            }

            var walls = await HoldProductQueries.WallsShowingAsync(db, [productId]);
            WallProductValues.ToShared(own, shared, own.Changed);
            WallProductValues.ToProposal(shared, own.Changed);
            shared.UpdatedAt = DateTimeOffset.UtcNow;
            db.WallHoldProducts.Remove(own);
            var rest = await db.WallHoldProducts.Where(o => o.ProductId == productId && o.WallId != wallId).ToListAsync();
            HoldProductWallMerge.Prune(db, rest, shared);
            await db.SaveChangesAsync();
            await Shapes.HoldModelUpkeep.PruneAsync(db, productId);
            return (true, (IReadOnlyCollection<Guid>)[.. walls.Append(wallId).Distinct()]);
        }, logger));
            return true;
        });
        logger.LogInformation("Wall {WallId}'s change of hold product {ProductId} taken over by {UserId}", wallId, productId, db.CurrentUserId);
    }

    public async Task DeclineAsync(Guid wallId, Guid productId, WallProductVersion version)
    {
        await using var db = await AdminContextAsync();
        await HoldProductRaces.RetryableAsync(() => HoldProductFeed.RunAsync(db, async () =>
        {
            var (_, own) = await LockedChangeAsync(db, wallId, productId, version);
            own.InQueue = false;
            await db.SaveChangesAsync();
            return (true, (IReadOnlyCollection<Guid>)[]);
        }, logger));
        logger.LogInformation("Wall {WallId}'s change of hold product {ProductId} declined by {UserId}", wallId, productId, db.CurrentUserId);
    }

    private static async Task<(HoldProduct Shared, WallHoldProduct Own)> LockedChangeAsync(
        BlocwerkDbContext db, Guid wallId, Guid productId, WallProductVersion version)
    {
        await HoldProductLocks.ProductsAsync(db, [productId]);
        var shared = await db.HoldProducts.SingleOrDefaultAsync(p => p.Id == productId && p.MergedIntoId == null)
            ?? throw new UserFacingException(NotAsSeen);
        var own = await db.WallHoldProducts.FirstOrDefaultAsync(o => o.WallId == wallId && o.ProductId == productId);
        return own is { InQueue: true } && new WallProductVersion(own.Id, own.Version) == version ? (shared, own) : throw new UserFacingException(NotAsSeen);
    }
}
