// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Core.WallTraining.Bundles;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Attention;

/// <content>An app admin's photos and products to approve, and the newly opened gyms.</content>
public sealed partial class AttentionService
{
    private async Task AddApprovalsAsync(List<AttentionEntry> found, BlocwerkDbContext db, CancellationToken ct)
    {
        await AddProductsAsync(found, db, ct);
        await AddWallChangesAsync(found, db, ct);

        // Counted and dated here: Wall Training's review service answers a browser session only, the app's key none.
        var waiting = await TrainingReviewService.Waiting(db).Select(b => b.ConfirmedAt).ToListAsync(ct);
        if (waiting.Count > 0)
        {
            var title = waiting.Count == 1 ? "1 photo waits for a decision" : $"{waiting.Count} photos wait for a decision";
            found.Add(new AttentionEntry(AttentionKind.TrainingPhotos, Guid.Empty, title, waiting.Min(), "/administration/wall-training")
            {
                Detail = "Look at each photo and where it comes from",
                LinkText = "Open Wall Training",
            });
        }
    }

    // No answer here: what a product would become is only seen in the queue.
    private static async Task AddProductsAsync(List<AttentionEntry> found, BlocwerkDbContext db, CancellationToken ct)
    {
        var rows = await HoldProductAdminService.Waiting(db)
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.UpdatedAt,
                p.Approval,
                Maker = db.HoldManufacturers.Where(m => m.Id == p.ManufacturerId).Select(m => m.Name).FirstOrDefault(),
                Creator = db.Users.IgnoreQueryFilters().Where(u => u.Id == p.CreatedByUserId).Select(u => u.CustomDisplayName ?? u.DisplayName).FirstOrDefault(),
            })
            .ToListAsync(ct);
        foreach (var product in rows)
        {
            var what = product.Approval == Enums.HoldApproval.Approved
                ? "A change to this product waits"
                : $"New product{(product.Creator is null ? string.Empty : $" · by {product.Creator}")}";
            found.Add(new AttentionEntry(
                AttentionKind.HoldProduct, product.Id, $"{product.Maker} · {product.Name}", product.UpdatedAt, "/administration/hold-products")
            {
                Detail = what,
                LinkText = "Open hold products",
            });
        }
    }

    // One entry for a product, however many walls changed it: the app keys an entry by its kind and id.
    private static async Task AddWallChangesAsync(List<AttentionEntry> found, BlocwerkDbContext db, CancellationToken ct)
    {
        // A wall's change and a wall's 3D shape wait in the same queue.
        var waiting = HoldProductAdminService.ChangedOnWalls(db)
            .Select(o => new { o.ProductId, o.WallId, o.UpdatedAt });
        var shapes = db.HoldProductModels.Where(m => m.InQueue && m.WallId != null)
            .Select(m => new { m.ProductId, WallId = m.WallId!.Value, m.UpdatedAt });
        var rows = await waiting.Concat(shapes)
            .Select(o => new
            {
                o.ProductId,
                o.WallId,
                o.UpdatedAt,
                Wall = db.Walls.IgnoreQueryFilters().Where(w => w.Id == o.WallId).Select(w => w.Name).FirstOrDefault(),
                Product = db.HoldProducts.Where(p => p.Id == o.ProductId)
                    .Select(p => db.HoldManufacturers.Where(m => m.Id == p.ManufacturerId).Select(m => m.Name).FirstOrDefault() + " · " + p.Name)
                    .FirstOrDefault(),
            })
            .ToListAsync(ct);
        foreach (var product in rows.GroupBy(r => r.ProductId))
        {
            var walls = product.Select(r => r.WallId).Distinct().Count();
            var what = walls == 1
                ? $"A wall's change to this product waits · {product.First().Wall}"
                : $"Changes by {walls} walls to this product wait";
            found.Add(new AttentionEntry(
                AttentionKind.HoldProduct, product.Key, product.First().Product ?? string.Empty, product.Min(r => r.UpdatedAt),
                "/administration/hold-products")
            {
                Detail = what,
                LinkText = "Open hold products",
            });
        }
    }

    private static async Task AddNewGymsAsync(List<AttentionEntry> found, BlocwerkDbContext db, CancellationToken ct)
    {
        // Past the hidden-accounts filter: an app admin reads who opened it.
        var rows = await AttentionWaiting.NewGyms(db)
            .Select(g => new
            {
                g.Id,
                g.Name,
                g.Address,
                g.CreatedAt,
                Owner = g.Owner.CustomDisplayName ?? g.Owner.DisplayName,
                Sections = db.Walls.IgnoreQueryFilters().Count(w => w.GymId == g.Id && w.Kind == Enums.WallKind.Section),
            })
            .ToListAsync(ct);
        foreach (var gym in rows)
        {
            var sections = gym.Sections == 1 ? "1 section" : $"{gym.Sections} sections";
            found.Add(new AttentionEntry(AttentionKind.NewGym, gym.Id, gym.Name, gym.CreatedAt, $"/gyms/{gym.Id}")
            {
                Detail = $"{gym.Address} · opened by {gym.Owner} · {sections}",
                LinkText = "Open the gym",
                GymId = gym.Id,
                Answers = [AttentionAnswer.LooksFine, AttentionAnswer.Hide],
            });
        }
    }
}
