// <copyright file="WallLookOverService.Unchanged.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.LookOver;

/// <summary>
/// The one bulk "still there" for holds the update could not find. It is not blind: only the holds that look unchanged
/// on the new photo, that no boulder uses, and that the user was shown and confirmed; everything else of that kind is
/// answered one by one (<see cref="LookOverRules.CanSettleAll"/> stays false for it).
/// </summary>
public sealed partial class WallLookOverService
{
    /// <inheritdoc/>
    public async Task<LookOverBulkResult> KeepUnchangedAsync(Guid wallId, IReadOnlyCollection<Guid> findingIds, CancellationToken ct = default)
    {
        var (db, access) = await OpenAsync(wallId, ct);
        await using (db)
        {
            var asked = findingIds.Distinct().ToList();
            var open = await db.WallLookOverFindings
                .Where(f => f.WallId == wallId && f.Status == LookOverFindingStatus.Open && f.Kind == LookOverFindingKind.NotFound
                    && f.LooksUnchanged == true && asked.Contains(f.Id))
                .ToListAsync(ct);
            var views = (await ToViewsAsync(db, wallId, open, access, ct)).ToDictionary(v => v.Id);
            using var batch = BeginBatch(wallId);
            using var feedScope = FeedScope.Begin(wallId, BatchLabel);
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var settled = 0;
            foreach (var finding in open.Where(f => views[f.Id] is { HoldKept: true, Boulders.Count: 0 }))
            {
                if (await ClaimAsync(db, finding.Id, LookOverFindingStatus.Open, ct))
                {
                    await SettleAsync(db, finding, views[finding.Id], access.UserId, ct);
                    settled++;
                }
            }

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            logger.LogInformation(
                "{Count} of {Asked} holds the update could not find, all looking unchanged, kept at once on wall {WallId} by {UserId}",
                settled, asked.Count, wallId, access.UserId);
            return new LookOverBulkResult(settled, asked.Count);
        }
    }
}
