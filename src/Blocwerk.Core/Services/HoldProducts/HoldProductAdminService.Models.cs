// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.HoldProducts.Grips;
using Blocwerk.Core.Services.HoldProducts.Shapes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>Walls' shapes: each waits in the queue of wall changes to be taken over or declined.</summary>
public sealed partial class HoldProductAdminService
{
    private const int MostChangesPerWall = 10;

    public async Task<IReadOnlyList<HoldModelChange>> ModelChangesAsync()
    {
        await using var db = await AdminContextAsync();
        var waiting = await db.HoldProductModels.AsNoTracking()
            .Where(m => m.InQueue && m.WallId != null).ToListAsync();

        // A few of each wall at a time, so that one wall can't hide the others'.
        var rows = waiting.GroupBy(m => m.WallId)
            .SelectMany(wall => wall.OrderBy(m => m.UpdatedAt).Take(MostChangesPerWall))
            .OrderBy(m => m.UpdatedAt).Take(MostChanges);
        var changes = new List<HoldModelChange>();
        foreach (var row in rows)
        {
            var wallId = row.WallId!.Value;
            var product = await HoldProductQueries.ViewAsync(db, row.ProductId, Admins, wallId: wallId);
            var wall = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId).Select(w => w.Name).FirstOrDefaultAsync();
            if (product is null || wall is null)
            {
                continue;
            }

            var by = await db.Users.IgnoreQueryFilters().AsNoTracking()
                .Where(u => u.Id == row.ChangedByUserId).Select(u => u.CustomDisplayName ?? u.DisplayName).FirstOrDefaultAsync();
            var shared = await db.HoldProductModels.AnyAsync(m => m.WallId == null && m.ProductId == row.ProductId && m.SetMemberId == row.SetMemberId);
            changes.Add(new HoldModelChange(
                row.Id, row.Version, wallId, wall, product, product.SetMembers.FirstOrDefault(m => m.Id == row.SetMemberId)?.Name,
                HoldModelViews.View(row), by, shared));
        }

        return changes;
    }

    public async Task TakeOverModelAsync(Guid modelId, int version)
    {
        await using var db = await AdminContextAsync();
        var productId = await ProductOfModelAsync(db, modelId);
        await HoldModelUpkeep.ForgettingAsync(db, modelFiles, [productId], () =>
            HoldProductRaces.RetryableAsync(() => HoldProductFeed.RunAsync(db, async () =>
            {
                var row = await LockedModelAsync(db, productId, modelId, version);
                var walls = await HoldProductQueries.WallsShowingAsync(db, [productId]);
                walls.Add(row.WallId!.Value);
                await ShareAsync(db, row);
                return (true, (IReadOnlyCollection<Guid>)[.. walls.Distinct()]);
            }, logger)));
        logger.LogInformation("Shape of hold product {ProductId} taken over by {UserId}", productId, db.CurrentUserId);
    }

    public async Task DeclineModelAsync(Guid modelId, int version)
    {
        await using var db = await AdminContextAsync();
        var productId = await ProductOfModelAsync(db, modelId);
        await HoldProductRaces.RetryableAsync(() => HoldProductFeed.RunAsync(db, async () =>
        {
            var row = await LockedModelAsync(db, productId, modelId, version);
            row.InQueue = false;
            row.Version++;
            await db.SaveChangesAsync();
            return (true, (IReadOnlyCollection<Guid>)[]);
        }, logger));
        logger.LogInformation("Shape of hold product {ProductId} declined by {UserId}", productId, db.CurrentUserId);
    }

    // The wall's shape takes the shared one's place; walls whose own is the same file have no own one any more.
    private static async Task ShareAsync(BlocwerkDbContext db, HoldProductModel row)
    {
        var shared = await db.HoldProducts.AsNoTracking().SingleAsync(p => p.Id == row.ProductId);
        if (shared.Approval != HoldApproval.Approved)
        {
            throw new UserFacingException($"Approve {shared.Name} first: until then nobody else would see the shape.");
        }

        if (!HoldModelViews.Keys(shared.SetMembers).Contains(row.SetMemberId))
        {
            throw new UserFacingException("That hold is only in the wall's own set. Take over the set first.");
        }

        var others = await db.HoldProductModels
            .Where(m => m.ProductId == row.ProductId && m.SetMemberId == row.SetMemberId && m.Id != row.Id).ToListAsync();
        // A wall's goes only when it says nothing the shared one will not: the same file, with no grips of its own or these.
        db.HoldProductModels.RemoveRange(others.Where(m => m.WallId is null
            || (m.Sha256.AsSpan().SequenceEqual(row.Sha256) && (m.Grips is null || GripJson.Same(m.Grips, row.Grips)))));
        await db.SaveChangesAsync();
        (row.WallId, row.InQueue) = (null, false);
        row.Version++;
        await db.SaveChangesAsync();
    }

    private static async Task<Guid> ProductOfModelAsync(BlocwerkDbContext db, Guid modelId) =>
        await db.HoldProductModels.Where(m => m.Id == modelId).Select(m => (Guid?)m.ProductId).FirstOrDefaultAsync()
        ?? throw new UserFacingException(NotAsSeen);

    private static async Task<HoldProductModel> LockedModelAsync(BlocwerkDbContext db, Guid productId, Guid modelId, int version)
    {
        await HoldProductLocks.ProductsAsync(db, [productId]);
        var row = await db.HoldProductModels.FirstOrDefaultAsync(m => m.Id == modelId && m.ProductId == productId);
        return row is { InQueue: true, WallId: not null } && row.Version == version ? row : throw new UserFacingException(NotAsSeen);
    }
}
