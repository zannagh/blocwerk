// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Contracts.Feed.Payloads;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Feed.Structure;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms;

/// <summary>
/// Tells the viewers of a gym's walls that access through the gym changed, as <c>PublicWalls.SetAsync</c> does for the
/// public flag: the gym was hidden or deleted (its walls are no longer public through it, and its maintainers lose them),
/// or one maintainer lost their role. Open streams and circuits decide their access again at once instead of at their
/// next periodic check. The rows are appended inside the caller's open transaction.
/// </summary>
internal static class GymWallRevocation
{
    /// <summary>The gym's walls and their live generation, read before the change (a delete clears their gym).</summary>
    public static async Task<List<(Guid Id, int Generation)>> WallsAsync(BlocwerkDbContext db, Guid gymId, CancellationToken ct)
    {
        var rows = await db.Walls.IgnoreQueryFilters().AsNoTracking().Where(w => w.GymId == gymId)
            .Select(w => new { w.Id, w.CurrentGeneration }).ToListAsync(ct);
        return rows.Select(w => (w.Id, w.CurrentGeneration)).ToList();
    }

    /// <summary>
    /// Adds the entry to each wall's activity that its owner's own switch would write as it turns private, for the walls
    /// that are public through the gym alone: a wall its owner made public stays as it is. The entry
    /// has no person as its actor (the Ghost row): who hid or deleted the gym stands in the gym's log. The caller saves.
    /// <c>PublicWalls.NoteShownGymAsync</c> writes the other direction.
    /// </summary>
    public static async Task RecordAsync(BlocwerkDbContext db, Guid gymId, CancellationToken ct)
    {
        var walls = await PublicWalls.ThroughGymAlone(db, gymId).Select(w => w.Id).ToListAsync(ct);
        db.ActivityLog.AddRange(walls.Select(id => new ActivityLogEntry
        {
            WallId = id,
            UserId = GhostUser.Id,
            Type = ActivityType.WallMadePrivate,
            Timestamp = DateTimeOffset.UtcNow,
        }));
    }

    /// <summary>
    /// <c>wall.updated</c> on each wall: every viewer, a visitor included, decides their access again. A wall that is no
    /// longer public is no longer a visitor's home wall.
    /// </summary>
    public static async Task ClosedAsync(
        BlocwerkDbContext db, IReadOnlyCollection<(Guid Id, int Generation)> walls, ILogger logger, CancellationToken ct = default)
    {
        await VisitorHomes.ClearAsync(db, walls.Select(w => w.Id).ToList(), logger, ct);
        await FeedBulkWrite.AppendAsync(
            db, "Gyms.Closed", walls.Select(w => FeedBulkRows.WallUpdated(w.Id, w.Generation, FeedAudience.Wall, null)), logger);
    }

    /// <summary>
    /// <c>member.changed</c> for <paramref name="userId"/> on each wall, as a removed wall member's row reads (the role
    /// they had): their own streams and circuits decide again.
    /// </summary>
    public static Task MemberRemovedAsync(
        BlocwerkDbContext db, IEnumerable<(Guid Id, int Generation)> walls, Guid userId, GymRole role, ILogger logger)
    {
        var had = (role == GymRole.Admin ? WallRole.Admin : WallRole.Moderator).ToString();
        return FeedBulkWrite.AppendAsync(
            db,
            "Gyms.MemberRemoved",
            walls.Select(w => StructureRows.Row(FeedKinds.MemberChanged, w.Id, userId, FeedAudience.Members, new MemberPayload(had))),
            logger);
    }
}
