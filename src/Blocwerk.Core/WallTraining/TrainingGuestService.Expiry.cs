// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.WallTraining;

/// <content>Deleting guests nobody has seen for <see cref="TrainingGuests.KeptFor"/>.</content>
public sealed partial class TrainingGuestService
{
    /// <summary>Returns how many guests were deleted.</summary>
    public async Task<int> ExpireAsync(CancellationToken ct = default)
    {
        var removed = 0;
        foreach (var guestId in await ExpiredAsync(ct))
        {
            try
            {
                removed += await ExpireOneAsync(guestId, ct) ? 1 : 0;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Somebody changed one of its photos at the same moment: the next sweep takes it.
                logger.LogWarning(ex, "Wall Training: a visitor's photos could not be deleted now.");
            }
        }

        return removed;
    }

    private async Task<IReadOnlyList<Guid>> ExpiredAsync(CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var seen = await db.TrainingGuests.AsNoTracking().Select(g => new { g.Id, g.LastSeenAt }).ToListAsync(ct);
        var cutoff = clock.GetUtcNow() - TrainingGuests.KeptFor;
        return [.. seen.Where(g => g.LastSeenAt <= cutoff).Select(g => g.Id)];
    }

    private async Task<bool> ExpireOneAsync(Guid guestId, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var guest = await db.TrainingGuests.FirstOrDefaultAsync(g => g.Id == guestId, ct);
        if (guest is null || clock.GetUtcNow() - guest.LastSeenAt < TrainingGuests.KeptFor)
        {
            return false;
        }

        var files = await RemovePhotosAsync(db, guestId, ct);
        db.TrainingGuests.Remove(guest);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        foreach (var left in store.TryDelete(files))
        {
            logger.LogWarning("Wall Training: the file {File} of an expired visitor could not be removed.", left);
        }

        return true;
    }

    // One an administrator approved stays, without its owner; every other goes with its files.
    private static async Task<List<string>> RemovePhotosAsync(BlocwerkDbContext db, Guid guestId, CancellationToken ct)
    {
        var files = new List<string>();
        foreach (var project in await db.TrainingProjects.Where(p => p.OwnerGuestId == guestId).ToListAsync(ct))
        {
            var versions = await db.TrainingBundles.Where(b => b.ProjectId == project.Id).ToListAsync(ct);
            if (versions.Any(b => b.ApprovedAt != null))
            {
                project.OwnerGuestId = null;
                continue;
            }

            files.AddRange(new[] { project.ImageFile, project.PreviewFile }.Concat(versions.Select(v => v.File)).Where(f => f.Length > 0));
            db.TrainingBundles.RemoveRange(versions);
            db.TrainingProjects.Remove(project);
        }

        return files;
    }
}
