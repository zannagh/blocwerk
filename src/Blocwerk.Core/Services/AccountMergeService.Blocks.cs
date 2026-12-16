// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// Blocks follow the merge in both directions: whoever blocked the source now blocks the target, and the source's own
/// blocks become the target's. A pair the target already has stays as it is, and a block between the two accounts goes,
/// since nobody blocks themselves. Without this the source's removal would cascade the blocks away.
/// </summary>
public partial class AccountMergeService
{
    private static async Task MergeBlocksAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        var sourceRows = await db.UserBlocks
            .Where(b => b.BlockerId == sourceUserId || b.BlockedId == sourceUserId)
            .ToListAsync();
        if (sourceRows.Count == 0)
        {
            return;
        }

        var pairs = (await db.UserBlocks.AsNoTracking()
                .Where(b => b.BlockerId == targetUserId || b.BlockedId == targetUserId)
                .Select(b => new { b.BlockerId, b.BlockedId })
                .ToListAsync())
            .Select(b => (b.BlockerId, b.BlockedId))
            .ToHashSet();

        // A key column can't change on a tracked entity: each moved block is a copy under the target's id.
        db.UserBlocks.RemoveRange(sourceRows);
        foreach (var row in sourceRows.OrderBy(r => r.CreatedAt))
        {
            var blocker = row.BlockerId == sourceUserId ? targetUserId : row.BlockerId;
            var blocked = row.BlockedId == sourceUserId ? targetUserId : row.BlockedId;
            if (blocker != blocked && pairs.Add((blocker, blocked)))
            {
                db.UserBlocks.Add(new UserBlock { BlockerId = blocker, BlockedId = blocked, CreatedAt = row.CreatedAt });
            }
        }

        await db.SaveChangesAsync();
    }
}
