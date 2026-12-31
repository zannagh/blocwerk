// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Feed.Structure;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Membership;
using Blocwerk.Core.Helpers;
using Blocwerk.Contracts.Feed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms.Removal;

/// <summary>Deletes a hidden gym for good, in the caller's transaction, and counts what that touches.</summary>
internal static class GymRemoval
{
    public static async Task<GymRemovalPreview> PreviewAsync(BlocwerkDbContext db, Gym gym, CancellationToken ct)
    {
        var sections = await SectionIdsAsync(db, gym.Id, ct);
        var boulders = db.Boulders.IgnoreQueryFilters().Where(b => sections.Contains(b.WallId));
        var attempts = db.Attempts.IgnoreQueryFilters().Where(a => boulders.Any(b => b.Id == a.BoulderId));
        var climbers = await attempts.Select(a => a.UserId)
            .Union(db.GymAscents.IgnoreQueryFilters().Where(a => a.GymId == gym.Id).Select(a => a.UserId))
            .Union(db.ClimbingSessions.IgnoreQueryFilters().Where(s => s.GymId == gym.Id).Select(s => s.UserId))
            .CountAsync(ct);
        return new GymRemovalPreview(
            gym.Name,
            sections.Count,
            await boulders.CountAsync(ct),
            await boulders.CountAsync(b => db.Attempts.IgnoreQueryFilters().Any(a => a.BoulderId == b.Id), ct),
            climbers,
            await db.Walls.IgnoreQueryFilters().CountAsync(w => w.GymId == gym.Id && w.Kind == WallKind.Board, ct));
    }

    /// <returns>The walls that left the gym, and the clips whose files go after the commit.</returns>
    public static async Task<(IReadOnlyList<Guid> Left, IReadOnlyList<BetaVideoFiles> Clips)> RunAsync(
        BlocwerkDbContext db, Gym gym, Guid admin, bool removeNames, ILogger logger, CancellationToken ct)
    {
        var left = await LetWallsGoAsync(db, gym.Id, logger, ct);
        var sections = await SectionIdsAsync(db, gym.Id, ct);
        var clips = await GymRemovalBoulders.StripAsync(db, sections, removeNames, logger, ct);
        await GymRemovalSections.StripAsync(db, sections, removeNames, ct);
        await GymRemovalRows.StripAsync(db, gym.Id, removeNames, logger, ct);
        db.GymLog.Add(new GymLogEntry { GymId = gym.Id, ActorId = admin, Type = GymLogType.Deleted, Details = removeNames ? null : gym.Name });
        GymRemovalRows.Blank(gym, admin, removeNames);
        await db.SaveChangesAsync(ct);
        return (left, clips);
    }

    private static Task<List<Guid>> SectionIdsAsync(BlocwerkDbContext db, Guid gymId, CancellationToken ct) =>
        db.Walls.IgnoreQueryFilters().Where(w => w.GymId == gymId && w.Kind == WallKind.Section).Select(w => w.Id).ToListAsync(ct);

    // As a wall that is taken out: private, a new invite link, the keys to its owner. The two-wall limit never refuses it.
    private static async Task<IReadOnlyList<Guid>> LetWallsGoAsync(BlocwerkDbContext db, Guid gymId, ILogger logger, CancellationToken ct)
    {
        var walls = await db.Walls.IgnoreQueryFilters().AsNoTracking().Where(w => w.GymId == gymId && w.Kind == WallKind.Board).ToListAsync(ct);
        foreach (var wall in walls)
        {
            // A wall its owner had made public is private from now on, which its activity says.
            if (wall.IsPublic)
            {
                db.ActivityLog.Add(new ActivityLogEntry
                {
                    WallId = wall.Id, UserId = GhostUser.Id, Type = ActivityType.WallMadePrivate, Timestamp = DateTimeOffset.UtcNow,
                });
            }

            await GymWallService.HandOverKeysAsync(db, wall, ct);
            var token = WallTokens.Create();
            await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wall.Id).ExecuteUpdateAsync(
                s => s.SetProperty(w => w.GymId, (Guid?)null).SetProperty(w => w.IsPublic, false).SetProperty(w => w.JoinToken, token)
                    .SetProperty(w => w.ShareToken, (string?)null), ct);
        }

        var ids = walls.ConvertAll(w => w.Id);
        await db.WallVisitLinks.IgnoreQueryFilters().Where(l => ids.Contains(l.WallId)).ExecuteDeleteAsync(ct);
        await VisitorHomes.ClearAsync(db, ids, logger, ct);
        await FeedBulkWrite.AppendAsync(
            db, "Gyms.Removed", walls.Select(w => FeedBulkRows.WallUpdated(w.Id, w.CurrentGeneration, FeedAudience.Wall, null)), logger);
        return ids;
    }
}
