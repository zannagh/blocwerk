// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.WallTraining.Bundles;

public sealed class TrainingReviewService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    TrainingGate gate,
    TrainingFileStore store,
    ILogger<TrainingReviewService> logger,
    TimeProvider? time = null) : ITrainingReviewService
{
    private readonly TimeProvider clock = time ?? TimeProvider.System;

    public async Task<TrainingReviewCounts> CountsAsync(CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        await gate.AdminAsync(db, ct);
        var rows = await db.TrainingBundles.AsNoTracking()
            .Select(b => new { Withdrawn = b.WithdrawnAt != null, Approved = b.ApprovedAt != null, Rejected = b.RejectedAt != null })
            .ToListAsync(ct);
        return new TrainingReviewCounts(
            rows.Count(r => !r.Withdrawn && !r.Approved && !r.Rejected),
            rows.Count(r => !r.Withdrawn && r.Approved),
            rows.Count(r => !r.Withdrawn && r.Rejected),
            rows.Count(r => r.Withdrawn));
    }

    public async Task<IReadOnlyList<TrainingReviewItem>> ListAsync(bool includeDecided = false, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        await gate.AdminAsync(db, ct);
        var rows = await db.TrainingBundles.AsNoTracking()
            .Where(b => b.WithdrawnAt == null && (includeDecided || (b.ApprovedAt == null && b.RejectedAt == null)))
            .Select(b => new TrainingReviewItem(
                b.Id,
                b.Version,
                b.ConfirmedAt,
                b.Source ?? string.Empty,
                b.RightsDetail,
                b.LicenceName,
                b.LicenceText,
                b.AuthorCredit,
                b.ApprovedAt != null,
                b.RejectedAt != null))
            .ToListAsync(ct);
        return [.. rows.OrderBy(r => r.ConfirmedAt)];
    }

    public async Task<byte[]?> ImageAsync(Guid bundleId, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        await gate.AdminAsync(db, ct);
        var file = await db.TrainingBundles.Where(b => b.Id == bundleId && b.WithdrawnAt == null).Select(b => b.File).FirstOrDefaultAsync(ct);
        if (string.IsNullOrEmpty(file) || await store.Files.ReadAsync(file, ct) is not { } zip)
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

    public Task<bool> ApproveAsync(Guid bundleId, CancellationToken ct = default) => DecideAsync(bundleId, approve: true, ct);

    public Task<bool> RejectAsync(Guid bundleId, CancellationToken ct = default) => DecideAsync(bundleId, approve: false, ct);

    private async Task<bool> DecideAsync(Guid bundleId, bool approve, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var admin = await gate.AdminAsync(db, ct);
        DateTimeOffset? at = clock.GetUtcNow();
        Guid? by = admin.Id;
        var (approvedAt, approvedBy, rejectedAt, rejectedBy) = approve ? (at, by, (DateTimeOffset?)null, (Guid?)null) : (null, null, at, by);
        var changed = await db.TrainingBundles
            .Where(b => b.Id == bundleId && b.WithdrawnAt == null)
            .ExecuteUpdateAsync(
                s => s.SetProperty(b => b.ApprovedAt, approvedAt)
                    .SetProperty(b => b.ApprovedByUserId, approvedBy)
                    .SetProperty(b => b.RejectedAt, rejectedAt)
                    .SetProperty(b => b.RejectedByUserId, rejectedBy),
                ct);
        if (changed == 1)
        {
            logger.LogInformation("Training bundle {BundleId} {Decision} by administrator {AdminId}.", bundleId, approve ? "approved" : "kept out", admin.Id);
        }

        return changed == 1;
    }
}
