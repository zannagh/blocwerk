// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.WallTraining.Bundles;

/// <content>
/// A visitor holds one undecided version of a photo: confirming again takes the place of the one no administrator has
/// decided on, so that confirming over and over stores no more. The row stays, without its file.
/// </content>
public sealed partial class TrainingBundleService
{
    private static async Task<List<TrainingBundle>> ReplacedAsync(
        BlocwerkDbContext db, TrainingOwner owner, Guid projectId, CancellationToken ct)
    {
        if (!owner.IsGuest)
        {
            return [];
        }

        return await db.TrainingBundles
            .Where(b => b.ProjectId == projectId && b.ApprovedAt == null && b.RejectedAt == null && b.WithdrawnAt == null
                && b.File != string.Empty)
            .ToListAsync(ct);
    }

    // On the tracked rows; returns the files to remove once saved.
    private static List<string> Replace(TrainingProject project, List<TrainingBundle> replaced)
    {
        var files = replaced.Select(b => b.File).ToList();
        foreach (var bundle in replaced)
        {
            project.StoredBytes -= bundle.SizeBytes;
            bundle.SizeBytes = 0;
            bundle.File = string.Empty;
        }

        return files;
    }

    private async Task<string?> RefusalAsync(
        BlocwerkDbContext db, TrainingOwner owner, Guid projectId, long incomingBytes, CancellationToken ct)
    {
        var replaced = (await ReplacedAsync(db, owner, projectId, ct)).Sum(b => b.SizeBytes);
        if (await quota.SendRefusalAsync(db, owner, incomingBytes, ct, replaced) is { } noRoom)
        {
            return noRoom;
        }

        var more = incomingBytes - replaced;
        return owner.IsGuest && more > 0 ? await quota.TotalRefusalAsync(db, owner, more, ct) : null;
    }

    // Before anything is built a second time: the tries of the hour, and the room of everybody and of all visitors.
    private async Task<long> AdmitVisitorAsync(Guid projectId, CancellationToken ct)
    {
        await using (var db = await dbContextFactory.CreateDbContextAsync(ct))
        {
            var owner = await gate.OwnerAsync(db, ct);
            if (!confirms.TryCount(owner.Id))
            {
                throw new TrainingRefusedException(TrainingConfirmLimit.Refusal);
            }
        }

        var (check, more) = await MeasureAsync(projectId, null, ct);
        return check is { NoRoom: { } full } ? throw new TrainingRefusedException(full) : more;
    }
}
