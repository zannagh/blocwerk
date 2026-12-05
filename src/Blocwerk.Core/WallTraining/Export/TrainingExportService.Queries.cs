// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining.Export;

public sealed partial class TrainingExportService
{
    /// <summary>
    /// Per photo, its newest approved version that is not withdrawn, when a version of it was approved in the window.
    /// The window uses approval time, so a version approved long after its confirm is not missed.
    /// </summary>
    private static async Task<List<ExportPhoto>> PhotosAsync(BlocwerkDbContext db, DateTimeOffset? since, DateTimeOffset until, CancellationToken ct)
    {
        var approved = await db.TrainingBundles.AsNoTracking()
            .Where(b => b.ApprovedAt != null && b.ApprovedAt < until && b.WithdrawnAt == null && b.File != string.Empty)
            .Select(b => new
            {
                b.Id, b.ProjectId, b.Version, b.File, b.Hash, b.ApprovedAt,
                b.Project.SimilarityHash, b.Project.MirrorSimilarityHash, b.Project.Sharpness,
            })
            .ToListAsync(ct);
        return [.. approved
            .GroupBy(b => b.ProjectId)
            .Where(g => since is null || g.Any(b => b.ApprovedAt >= since))
            .Select(g => g.MaxBy(b => b.Version)!)
            .OrderBy(b => b.ProjectId)
            .Select(b => new ExportPhoto(b.ProjectId, b.Id, b.Version, b.File, b.Hash, b.SimilarityHash, b.MirrorSimilarityHash, b.Sharpness))];
    }

    /// <summary>The versions withdrawn in the window, with their hashes, so a trainer can drop earlier copies.</summary>
    private static async Task<List<object>> WithdrawnAsync(BlocwerkDbContext db, DateTimeOffset? since, DateTimeOffset until, CancellationToken ct)
    {
        var rows = await db.TrainingBundles.AsNoTracking()
            .Where(b => b.WithdrawnAt != null && b.WithdrawnAt < until)
            .Select(b => new { b.Id, b.ProjectId, b.Version, b.Hash, b.WithdrawnAt })
            .ToListAsync(ct);
        return [.. rows
            .Where(b => since is null || b.WithdrawnAt >= since)
            .OrderBy(b => b.WithdrawnAt)
            .Select(b => (object)new { bundle = b.Id, project = b.ProjectId, version = b.Version, sha256 = b.Hash, withdrawnAt = b.WithdrawnAt })];
    }

    private async Task RecordAsync(
        BlocwerkDbContext db,
        Guid adminId,
        DateTimeOffset? since,
        DateTimeOffset until,
        ExportReport report,
        int withdrawn,
        IReadOnlyList<ExportPhoto> photos,
        TrainingSplitPlan plan,
        IReadOnlyDictionary<Guid, string> stored,
        CancellationToken ct)
    {
        db.TrainingExports.Add(new TrainingExport
        {
            AdminUserId = adminId, At = clock.GetUtcNow(), Since = since, Until = until, Bundles = report.Exported.Count, Withdrawn = withdrawn,
        });

        // Splits stay for good: new photos get theirs, and a group joined with a test one moves to test.
        foreach (var photo in photos.Where(p => report.Exported.Contains(p.BundleId)))
        {
            var split = plan.Splits[photo.ProjectId];
            if (!stored.TryGetValue(photo.ProjectId, out var before))
            {
                db.TrainingSplits.Add(new TrainingSplit { ProjectId = photo.ProjectId, Split = split, Group = plan.Groups[photo.ProjectId], AssignedAt = until });
            }
            else if (before != split)
            {
                var row = await db.TrainingSplits.SingleAsync(s => s.ProjectId == photo.ProjectId, ct);
                (row.Split, row.Group, row.AssignedAt) = (split, plan.Groups[photo.ProjectId], until);
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
