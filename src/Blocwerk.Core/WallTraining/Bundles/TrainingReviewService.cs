// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.WallTraining.Bundles;

public sealed partial class TrainingReviewService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    TrainingGate gate,
    TrainingFileStore store,
    TrainingReviewCache cache,
    ILogger<TrainingReviewService> logger,
    TimeProvider? time = null) : ITrainingReviewService
{
    private readonly TimeProvider clock = time ?? TimeProvider.System;

    public async Task<TrainingReviewCounts> CountsAsync(CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        await gate.AdminAsync(db, ct);
        var live = db.TrainingBundles.Where(b => b.WithdrawnAt == null);
        return new TrainingReviewCounts(
            await Waiting(db).CountAsync(ct),
            await live.CountAsync(b => b.ApprovedAt != null, ct),
            await live.CountAsync(b => b.RejectedAt != null, ct),
            await db.TrainingBundles.CountAsync(b => b.WithdrawnAt != null, ct));
    }

    public async Task<IReadOnlyList<TrainingReviewItem>> ListAsync(bool decided = false, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        await gate.AdminAsync(db, ct);
        var query = decided
            ? db.TrainingBundles.Where(b => b.WithdrawnAt == null && (b.ApprovedAt != null || b.RejectedAt != null))
            : Waiting(db);
        var rows = await query.AsNoTracking()
            .Select(b => new
            {
                Item = new TrainingReviewItem(
                    b.Id,
                    b.Version,
                    b.ConfirmedAt,
                    b.Source ?? string.Empty,
                    b.RightsDetail,
                    b.LicenceName,
                    b.LicenceText,
                    b.AuthorCredit,
                    b.ApprovedAt != null,
                    b.RejectedAt != null,
                    b.RejectionReason,
                    b.Project.Sharpness < TrainingConfirmGates.BlurryBelow,
                    null,
                    b.ApprovedAt ?? b.RejectedAt),
                b.File,
            })
            .ToListAsync(ct);
        if (decided)
        {
            return [.. rows.Select(r => r.Item).OrderByDescending(r => r.ConfirmedAt)];
        }

        return [.. rows.OrderBy(r => r.Item.ConfirmedAt).Select(r => r.Item with { Shapes = Outlines(r.Item.BundleId, r.File) })];
    }

    public async Task<byte[]?> ThumbnailAsync(Guid bundleId, CancellationToken ct = default)
    {
        // Asked of the database first, also for a kept copy: a withdrawn version is not shown again.
        if (await FileOfAsync(bundleId, ct) is not { } file)
        {
            return null;
        }

        if (cache.Get<byte[]>(bundleId) is { } kept)
        {
            return kept;
        }

        var small = await ReadImageAsync(bundleId, file, ct) is { } image ? TrainingReviewThumbnail.Of(image) : null;
        if (small is not null)
        {
            cache.Set(bundleId, small);
        }

        return small;
    }

    public async Task<byte[]?> ImageAsync(Guid bundleId, CancellationToken ct = default) =>
        await FileOfAsync(bundleId, ct) is { } file ? await ReadImageAsync(bundleId, file, ct) : null;

    private async Task<string?> FileOfAsync(Guid bundleId, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        await gate.AdminAsync(db, ct);
        var file = await db.TrainingBundles.Where(b => b.Id == bundleId && b.WithdrawnAt == null).Select(b => b.File).FirstOrDefaultAsync(ct);
        return string.IsNullOrEmpty(file) ? null : file;
    }

    private TrainingReviewShapes? Outlines(Guid bundleId, string file)
    {
        if (cache.Get<TrainingReviewShapes>(bundleId) is { } kept)
        {
            return kept;
        }

        var shapes = store.Files.ResolvePhysicalPath(file) is { } path ? TrainingReviewOutlines.Read(path) : null;
        if (shapes is not null)
        {
            cache.Set(bundleId, shapes);
        }

        return shapes;
    }

    private async Task<byte[]?> ReadImageAsync(Guid bundleId, string file, CancellationToken ct)
    {
        if (await store.Files.ReadAsync(file, ct) is not { } zip)
        {
            return null;
        }

        // A damaged bundle shows no image; it is not served half-checked.
        IReadOnlyDictionary<string, byte[]> files;
        try
        {
            files = BundleZip.Read(zip);
        }
        catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException)
        {
            logger.LogWarning(ex, "Training bundle {BundleId} cannot be read.", bundleId);
            return null;
        }

        if (!files.TryGetValue(BundleZip.ImageEntry, out var image))
        {
            logger.LogWarning("Training bundle {BundleId} has no image.", bundleId);
            return null;
        }

        return image;
    }

    // Undecided, not withdrawn, and no newer version of the same photo: an older one is replaced.
    internal static IQueryable<TrainingBundle> Waiting(BlocwerkDbContext db) =>
        db.TrainingBundles.Where(b => b.WithdrawnAt == null && b.ApprovedAt == null && b.RejectedAt == null && b.File != string.Empty
            && !db.TrainingBundles.Any(n => n.ProjectId == b.ProjectId && n.Version > b.Version && n.WithdrawnAt == null));
}
