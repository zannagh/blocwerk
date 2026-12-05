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

    // Another app instance stored the same photo's split first (PostgreSQL unique violation).
    private static bool IsDuplicateKey(Exception ex)
    {
        for (Exception? e = ex; e is not null; e = e.InnerException)
        {
            if (e is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Plans the splits against every stored one, stores the new photos' splits and records the download, in one
    /// serializable transaction: a second download at the same moment (another app instance) is refused, never left
    /// holding splits that clash. A new photo's split is stored even when it is later left out (blurry, damaged); it is
    /// decided for good either way. Stored splits are never rewritten.
    /// </summary>
    private async Task<(List<ExportPhoto> Photos, List<object> Withdrawn, TrainingSplitPlan Plan, Guid ExportId)> ReserveAsync(
        BlocwerkDbContext db, Guid adminId, DateTimeOffset? since, DateTimeOffset until, CancellationToken ct)
    {
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            var photos = await PhotosAsync(db, since, until, ct);
            var withdrawn = await WithdrawnAsync(db, since, until, ct);
            var stored = await db.TrainingSplits.AsNoTracking()
                .Select(s => new StoredSplit(s.ProjectId, s.Split, s.Group, s.SimilarityHash, s.MirrorSimilarityHash))
                .ToListAsync(ct);
            var plan = TrainingSplitPlanner.Plan(photos, stored);
            foreach (var photo in photos.Where(p => plan.New.Contains(p.ProjectId)))
            {
                db.TrainingSplits.Add(new TrainingSplit
                {
                    ProjectId = photo.ProjectId,
                    Split = plan.Splits[photo.ProjectId],
                    Group = plan.Groups[photo.ProjectId],
                    AssignedAt = until,
                    SimilarityHash = photo.SimilarityHash,
                    MirrorSimilarityHash = photo.MirrorSimilarityHash,
                });
            }

            var export = new TrainingExport { AdminUserId = adminId, At = clock.GetUtcNow(), Since = since, Until = until };
            db.TrainingExports.Add(export);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            db.ChangeTracker.Clear();
            return (photos, withdrawn, plan, export.Id);
        }
        catch (Exception ex) when (TrainingConflicts.IsConflict(ex) || IsDuplicateKey(ex))
        {
            // Only a clash with another download; any other database error is reported as itself.
            throw new TrainingRefusedException(BusyMessage);
        }
    }
}
