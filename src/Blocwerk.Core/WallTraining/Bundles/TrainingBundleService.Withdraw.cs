// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.WallTraining.Bundles;

public sealed partial class TrainingBundleService
{
    public async Task<bool> WithdrawAsync(Guid projectId, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var user = await gate.OwnerAsync(db);
        var project = await db.TrainingProjects.FirstOrDefaultAsync(p => p.Id == projectId && p.OwnerUserId == user.Id, ct);
        if (project is null || project.State == TrainingProjectState.Withdrawn)
        {
            return false;
        }

        var bundles = await db.TrainingBundles.Where(b => b.ProjectId == projectId).ToListAsync(ct);
        var now = clock.GetUtcNow();
        var files = new List<string?> { project.ImageFile, project.PreviewFile };
        foreach (var bundle in bundles)
        {
            files.Add(bundle.File);
            bundle.File = string.Empty;
            bundle.WithdrawnAt ??= now;
        }

        // Only the facts a trainer needs to drop old copies stay: ids, hashes, dates.
        project.State = TrainingProjectState.Withdrawn;
        project.ImageFile = string.Empty;
        project.PreviewFile = string.Empty;
        project.DraftJson = null;
        project.ProposalJson = null;
        project.StoredBytes = 0;
        project.UpdatedAt = now;
        await db.SaveChangesAsync(ct);

        foreach (var left in store.TryDelete(files))
        {
            logger.LogWarning("Training project {ProjectId} was withdrawn, but the file {File} could not be removed.", projectId, left);
        }

        logger.LogInformation("Training project {ProjectId}: withdrawn with {Count} version(s).", projectId, bundles.Count);
        return true;
    }
}
