// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>The approval queue: new products and proposed changes wait here until an app admin approves or rejects them.</summary>
public sealed partial class HoldProductAdminService
{
    private static readonly HoldProductViewer Admins = new(Guid.Empty, IsAppAdmin: true);

    public async Task<IReadOnlyList<HoldProductReview>> ApprovalQueueAsync()
    {
        await using var db = await AdminContextAsync();
        var waiting = await Waiting(db).AsNoTracking()
            .OrderBy(p => p.UpdatedAt)
            .Select(p => new { p.Id, p.ManufacturerId, p.CreatedByUserId })
            .ToListAsync();
        var reviews = new List<HoldProductReview>();
        foreach (var row in waiting)
        {
            var view = (await HoldProductQueries.ViewAsync(db, row.Id, Admins))!;
            var newMaker = await db.HoldManufacturers.AnyAsync(m => m.Id == row.ManufacturerId && m.Approval != HoldApproval.Approved);
            var creator = await db.Users.IgnoreQueryFilters().AsNoTracking()
                .Where(u => u.Id == row.CreatedByUserId).Select(u => u.CustomDisplayName ?? u.DisplayName).FirstOrDefaultAsync();
            var wallIds = await HoldProductQueries.WallsShowingAsync(db, [row.Id]);
            var walls = await db.Walls.IgnoreQueryFilters().AsNoTracking().Where(w => wallIds.Contains(w.Id)).Select(w => w.Name).ToListAsync();
            reviews.Add(new HoldProductReview(view, newMaker, creator, [.. walls.Order()], HoldProductReviewVersion.Of(view)));
        }

        return reviews;
    }

    /// <summary>The products that wait for an app admin.</summary>
    internal static IQueryable<HoldProduct> Waiting(Data.BlocwerkDbContext db) =>
        db.HoldProducts.Where(p => p.MergedIntoId == null && (p.Approval == HoldApproval.Waiting || p.ProposalApproval == HoldApproval.Waiting));

    public Task ApproveAsync(Guid productId, string reviewed) => DecideAsync(productId, reviewed, "approved", (db, row) => Approve(db, row));

    public Task RejectAsync(Guid productId, string reviewed) => DecideAsync(productId, reviewed, "rejected", (_, row) =>
    {
        if (row.ProposalApproval == HoldApproval.Waiting && row.Approval == HoldApproval.Approved)
        {
            row.CloseProposal(HoldApproval.Rejected);
        }
        else
        {
            row.Approval = HoldApproval.Rejected;
        }

        return Task.CompletedTask;
    });

    private static async Task Approve(Data.BlocwerkDbContext db, HoldProduct row)
    {
        if (row.Approval != HoldApproval.Approved)
        {
            row.Approval = HoldApproval.Approved;
            var maker = await db.HoldManufacturers.SingleAsync(m => m.Id == row.ManufacturerId);
            maker.Approval = HoldApproval.Approved;
            return;
        }

        var key = HoldMatchKey.Of(row.ProposedName);
        if (row.ProposedName is not null && key != row.MatchKey
            && await db.HoldProducts.AnyAsync(p => p.Id != row.Id && p.ManufacturerId == row.ManufacturerId && p.MergedIntoId == null && p.MatchKey == key))
        {
            throw new UserFacingException($"This manufacturer already has a product called {row.ProposedName}. Merge the two instead.");
        }

        row.ApplyProposal();
    }

    private async Task DecideAsync(Guid productId, string reviewed, string decision, Func<Data.BlocwerkDbContext, HoldProduct, Task> decide)
    {
        await using var db = await AdminContextAsync();
        await HoldProductRaces.RetryableAsync(() => HoldProductFeed.RunAsync(db, async () =>
        {
            await HoldProductLocks.ProductsAsync(db, [productId]);
            var row = await db.HoldProducts.SingleOrDefaultAsync(p => p.Id == productId && p.MergedIntoId == null)
                ?? throw new UserFacingException("That product was merged or no longer exists. Reload the page.");
            if (row.Approval == HoldApproval.Approved && row.ProposalApproval != HoldApproval.Waiting)
            {
                throw new UserFacingException("Nothing of that product is waiting any more. Reload the page.");
            }

            // The row is locked: what the admin looked at is either what is decided now, or nothing is.
            if (HoldProductReviewVersion.Of((await HoldProductQueries.ViewAsync(db, row.Id, Admins))!) != reviewed)
            {
                throw new UserFacingException("This product changed since you opened it; look again.");
            }

            var walls = await HoldProductQueries.WallsShowingAsync(db, [row.Id]);
            await decide(db, row);
            row.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
            await HoldProductWallMerge.PruneAsync(db, row);
            return (true, walls);
        }, logger));
        logger.LogInformation("Hold product {ProductId} {Decision} by {UserId}", productId, decision, db.CurrentUserId);
    }
}
