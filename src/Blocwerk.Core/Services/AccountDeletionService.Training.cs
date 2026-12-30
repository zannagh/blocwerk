// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

public partial class AccountDeletionService
{
    private static async Task<IReadOnlyList<string>> TrainingFileNamesAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct)
    {
        var rows = await db.TrainingProjects
            .Where(p => p.OwnerUserId == userId)
            .Select(p => new { p.ImageFile, p.PreviewFile })
            .ToListAsync(ct);
        var bundles = await db.TrainingBundles
            .Where(b => b.Project.OwnerUserId == userId && b.File != string.Empty)
            .Select(b => b.File)
            .ToListAsync(ct);
        return [.. rows.SelectMany(r => new[] { r.ImageFile, r.PreviewFile }), .. bundles];
    }

    private static async Task EraseWallTrainingAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct)
    {
        // The agreements first: whoever is making a photo of a wall holds its row. Every photo of such a wall belongs to
        // this account and goes below, so the wall's next owner starts with the switch off and nothing made from it.
        await db.WallTrainingConsents.IgnoreQueryFilters().Where(c => c.GivenByUserId == userId).ExecuteDeleteAsync(ct);
        await db.TrainingProjects.Where(p => p.OwnerUserId == userId).ExecuteDeleteAsync(ct);
        await db.TrainingAccesses.Where(a => a.UserId == userId).ExecuteDeleteAsync(ct);
        await db.TrainingNoticeReads.Where(n => n.UserId == userId).ExecuteDeleteAsync(ct);
    }

    // After the commit, like the beta clips: a file that cannot be removed is logged for removal by hand.
    private void DeleteTrainingFiles(Guid userId, IReadOnlyList<string> names)
    {
        foreach (var left in trainingFiles?.TryDelete(names) ?? names)
        {
            logger.LogWarning("Account {UserId} was erased, but the training file {File} could not be removed.", userId, left);
        }
    }
}
