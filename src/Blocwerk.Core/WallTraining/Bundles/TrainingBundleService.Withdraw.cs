// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.WallTraining.Bundles;

public sealed partial class TrainingBundleService
{
    public Task<bool> WithdrawAsync(Guid projectId, CancellationToken ct = default) =>
        TrainingConflicts.RetryOnceAsync(() => WithdrawOnceAsync(projectId, ct));

    private async Task<bool> WithdrawOnceAsync(Guid projectId, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);

        // In one serializable transaction with the reads, so a confirm committing meanwhile (another tab) either is seen
        // here, its file removed with the rest, or fails itself.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var user = await gate.OwnerAsync(db);
        var project = await db.TrainingProjects.FirstOrDefaultAsync(p => p.Id == projectId && p.OwnerUserId == user.Id, ct);
        if (project is null)
        {
            return false;
        }

        var files = await TrainingWithdrawal.StripAsync(db, project, clock.GetUtcNow(), ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        foreach (var left in store.TryDelete(files))
        {
            logger.LogWarning("Training project {ProjectId} was withdrawn, but the file {File} could not be removed.", projectId, left);
        }

        logger.LogInformation("Training project {ProjectId}: withdrawn.", projectId);
        return true;
    }
}
