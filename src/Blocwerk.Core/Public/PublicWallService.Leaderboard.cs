// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Public;

/// <content>Who sees the leaderboard of a public wall.</content>
public sealed partial class PublicWallService
{
    /// <summary>The refusal of showing the leaderboard of a wall that is not public by its owner's choice.</summary>
    public const string LeaderboardRefusal = "Only a public wall can show its leaderboard to visitors.";

    /// <inheritdoc />
    public async Task<bool> ShowLeaderboardAsync(Guid wallId, bool shown, CancellationToken ct = default)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var (wall, user) = await OwnedWallAsync(db, wallId, "Showing the leaderboard to visitors", ct);
        if (shown && (!publicWalls.Enabled || !PublicWalls.IsFlagged(wall) || wall.IsDemo || wall.GymId is not null))
        {
            throw new UserFacingException(LeaderboardRefusal);
        }

        // The setting and its audit entry in one transaction, as for the public flag.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var changed = await PublicWalls.SetLeaderboardAsync(db, wallId, user.Id, shown, ct);
        if (changed)
        {
            var type = shown ? ActivityType.VisitorLeaderboardShown : ActivityType.VisitorLeaderboardHidden;
            db.ActivityLog.Add(new ActivityLogEntry { WallId = wallId, UserId = user.Id, Type = type, Timestamp = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Wall {WallId}: {Change} by its owner {UserId}", wallId, type, user.Id);
        }

        await transaction.CommitAsync(ct);
        return changed;
    }
}
