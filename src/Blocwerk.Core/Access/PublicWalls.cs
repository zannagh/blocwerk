// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Access;

/// <summary>
/// The one reader of <see cref="Wall.IsPublic"/> (besides the wall query filter of a <see cref="BlocwerkDbContext.PublicOnly"/>
/// context). A page or service that wants to know whether a wall is public asks here; a test fails when
/// <c>.IsPublic</c> is read or written anywhere else. Only the wall's owner makes a wall public (<c>PublicWallService</c>).
/// </summary>
public static class PublicWalls
{
    /// <summary>
    /// The public walls among <paramref name="walls"/> that a visitor may read now: a wall in update mode is not among
    /// them (its members do not see it either), and reads as a private wall until the update ends.
    /// </summary>
    /// <param name="walls">The walls to narrow.</param>
    /// <returns>The walls whose flag is set, or that belong to a gym that is not hidden, and that are not being updated.</returns>
    public static IQueryable<Wall> OnlyPublic(this IQueryable<Wall> walls) =>
        walls.MadePublic().Where(w => !w.UnderMaintenance);

    /// <summary>The public walls among <paramref name="walls"/>, those being updated just now included.</summary>
    /// <param name="walls">The walls to narrow.</param>
    /// <returns>The walls whose flag is set, or that belong to a gym that is not hidden; never a gym's section.</returns>
    internal static IQueryable<Wall> MadePublic(this IQueryable<Wall> walls) =>
        walls.OnlyBoards().Where(w => w.IsPublic || (w.Gym != null && !w.Gym.IsHidden));

    /// <summary>
    /// Whether a link to the wall opens no more than its public page: it is public by its flag or its gym, also while it is
    /// being updated. Never the demo wall, whose climbers are made up and whose link the app reads. By the stored value on
    /// purpose, also while public walls are switched off for the whole server: whoever read the public page before still
    /// remembers its made-up names, and a link that names people then would explain them.
    /// </summary>
    /// <param name="db">Any context.</param>
    /// <param name="wallId">The wall.</param>
    /// <returns>True for a public wall that is not the demo.</returns>
    internal static Task<bool> IsFlaggedAsync(BlocwerkDbContext db, Guid wallId) =>
        db.Walls.IgnoreQueryFilters().MadePublic().AnyAsync(w => w.Id == wallId && !w.IsDemo);

    /// <summary>
    /// Whether a share link belongs to a public wall. It opens nobody's words or deeds there: a member reads them as a
    /// member, and everybody else on the public page.
    /// </summary>
    /// <param name="db">Any context.</param>
    /// <param name="shareToken">The token of the link.</param>
    /// <returns>True for the link of a public wall that is not the demo.</returns>
    internal static Task<bool> IsLinkOfAsync(BlocwerkDbContext db, string shareToken) =>
        db.Walls.IgnoreQueryFilters().SharedWith(shareToken).MadePublic().AnyAsync(w => !w.IsDemo);

    /// <summary>The walls that are public through their gym alone, not by their owner's own flag: what hiding or deleting the gym closes.</summary>
    /// <param name="db">Any context; the filters are ignored.</param>
    /// <param name="gymId">The gym.</param>
    /// <returns>The walls.</returns>
    internal static IQueryable<Wall> ThroughGymAlone(BlocwerkDbContext db, Guid gymId) =>
        db.Walls.IgnoreQueryFilters().OnlyBoards().Where(w => w.GymId == gymId && !w.IsPublic);

    /// <summary>Whether <paramref name="wall"/> carries the flag (the stored value, whatever the instance switch says).</summary>
    /// <param name="wall">A loaded wall.</param>
    /// <returns>The stored flag.</returns>
    internal static bool IsFlagged(Wall wall) => wall.IsPublic;

    /// <summary>
    /// Sets the flag in one conditional statement: only where the value differs, only for <paramref name="ownerId"/>'s own
    /// wall, and never to public for the demo wall (any wall can be made private), so two overlapping calls cannot both think they changed it. Must run inside the
    /// caller's transaction, which also holds the audit entry. A change appends <c>wall.updated</c>, so an open stream of a
    /// visitor decides its access again at once.
    /// </summary>
    /// <param name="db">A context with an open transaction.</param>
    /// <param name="wall">The wall, as read for the owner check.</param>
    /// <param name="ownerId">The caller, who must own the wall.</param>
    /// <param name="isPublic">The new value.</param>
    /// <param name="logger">Logs a failed feed append.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>True when this call changed the flag.</returns>
    internal static async Task<bool> SetAsync(
        BlocwerkDbContext db, Wall wall, Guid ownerId, bool isPublic, ILogger logger, CancellationToken ct)
    {
        var changed = await db.Walls.IgnoreQueryFilters()
            .Where(w => w.Id == wall.Id && w.OwnerId == ownerId && (!isPublic || !w.IsDemo) && w.IsPublic != isPublic)
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.IsPublic, isPublic).SetProperty(w => w.VisitorsSeeLeaderboard, false), ct) > 0;
        if (changed)
        {
            if (!isPublic)
            {
                await VisitorHomes.ClearAsync(db, [wall.Id], logger, ct);
            }

            await FeedBulkWrite.AppendAsync(
                db, "PublicWalls.Set", [FeedBulkRows.WallUpdated(wall.Id, wall.CurrentGeneration, FeedAudience.Wall, null)], logger);
        }

        return changed;
    }

    /// <summary>
    /// Shows the leaderboard to visitors of a public wall, or hides it, in one conditional statement: only for
    /// <paramref name="ownerId"/>'s own wall, only where the value differs, and shown only while the wall itself is public.
    /// </summary>
    /// <param name="db">A context with an open transaction.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="ownerId">The caller, who must own the wall.</param>
    /// <param name="shown">The new value.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>True when this call changed it.</returns>
    internal static async Task<bool> SetLeaderboardAsync(BlocwerkDbContext db, Guid wallId, Guid ownerId, bool shown, CancellationToken ct) =>
        await db.Walls.IgnoreQueryFilters()
            .Where(w => w.Id == wallId && w.OwnerId == ownerId && w.VisitorsSeeLeaderboard != shown && (!shown || (w.IsPublic && !w.IsDemo && w.GymId == null)))
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.VisitorsSeeLeaderboard, shown), ct) > 0;

    /// <summary>Whether a visitor of the wall sees its leaderboard. Never on a gym's wall, whose owner has no such setting.</summary>
    /// <param name="db">A public-only context, so a private wall is never found.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>True when the owner switched it on.</returns>
    internal static Task<bool> ShowsLeaderboardAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct) =>
        db.Walls.OnlyPublic().AnyAsync(w => w.Id == wallId && w.VisitorsSeeLeaderboard && w.GymId == null, ct);

    /// <summary>Whether the owner switched the leaderboard on for visitors of <paramref name="wall"/> (the stored value).</summary>
    /// <param name="wall">A loaded wall.</param>
    /// <returns>The stored value.</returns>
    internal static bool LeaderboardIsOn(Wall wall) => wall.VisitorsSeeLeaderboard;

    /// <summary>The owner, the flag and the demo mark of a wall as they are stored now, inside the caller's transaction.</summary>
    /// <param name="db">A context with an open transaction.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The three values, or null when the wall is gone.</returns>
    internal static async Task<(Guid OwnerId, bool Flagged, bool IsDemo)?> StoredAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        var row = await db.Walls.IgnoreQueryFilters().AsNoTracking().Where(w => w.Id == wallId)
            .Select(w => new { w.OwnerId, Flagged = w.IsPublic, w.IsDemo }).FirstOrDefaultAsync(ct);
        return row is null ? null : (row.OwnerId, row.Flagged, row.IsDemo);
    }

    /// <summary>
    /// Makes <paramref name="wallId"/> private in one statement, when its owner changes without the new owner's doing
    /// (the old owner's account was deleted): the checklist was the old owner's, so the new one starts from a private wall.
    /// The audit entry has no person as its actor (the Ghost row). The erasure appends the wall's resync itself.
    /// </summary>
    /// <param name="db">The erasure's context, inside its transaction; the membership filter is ignored.</param>
    /// <param name="wallId">The wall that changed hands.</param>
    /// <param name="logger">Logs a failed feed append.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>True when the wall was public.</returns>
    internal static async Task<bool> ClearOnHandoverAsync(BlocwerkDbContext db, Guid wallId, ILogger logger, CancellationToken ct)
    {
        var cleared = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId && w.IsPublic)
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.IsPublic, false).SetProperty(w => w.VisitorsSeeLeaderboard, false), ct) > 0;
        if (cleared)
        {
            await VisitorHomes.ClearAsync(db, [wallId], logger, ct);
            db.ActivityLog.Add(new ActivityLogEntry
            {
                WallId = wallId, UserId = GhostUser.Id, Type = ActivityType.WallMadePrivate, Timestamp = DateTimeOffset.UtcNow,
            });
            await db.SaveChangesAsync(ct);
        }

        return cleared;
    }

    /// <summary>
    /// Takes a wall out of its gym in one statement: it becomes a private home wall, whatever its own flag said, and its
    /// invite link is replaced, as the gym's people could hold it. Only for the wall's owner or an admin of that gym, checked in
    /// the same statement. Must run inside the caller's transaction, which also holds the audit entry. A change appends
    /// <c>wall.updated</c>, so everybody with the wall open, visitors and the gym's people, decides their access again.
    /// It is also no longer the home wall of anybody but its owner and its members.
    /// </summary>
    /// <param name="db">A context with an open transaction.</param>
    /// <param name="wall">The wall, as read before.</param>
    /// <param name="userId">The caller.</param>
    /// <param name="logger">Logs a failed feed append.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>True when this call took it out.</returns>
    internal static async Task<bool> LeaveGymAsync(BlocwerkDbContext db, Wall wall, Guid userId, ILogger logger, CancellationToken ct)
    {
        var joinToken = Services.WallTokens.Create();
        var left = await db.Walls.IgnoreQueryFilters()
            .Where(w => w.Id == wall.Id && w.Kind == WallKind.Board && w.GymId != null && w.GymId == wall.GymId
                && (w.OwnerId == userId
                    || db.GymMembers.Any(m => m.GymId == w.GymId && m.UserId == userId && m.Role == GymRole.Admin)))
            .ExecuteUpdateAsync(
                s => s.SetProperty(w => w.GymId, (Guid?)null).SetProperty(w => w.IsPublic, false).SetProperty(w => w.JoinToken, joinToken), ct) > 0;
        if (left)
        {
            await VisitorHomes.ClearAsync(db, [wall.Id], logger, ct);
            await FeedBulkWrite.AppendAsync(
                db, "PublicWalls.LeaveGym", [FeedBulkRows.WallUpdated(wall.Id, wall.CurrentGeneration, FeedAudience.Wall, null)], logger);
        }

        return left;
    }

    /// <summary>
    /// Notes in the log of a gym's walls that they are public again, as the gym is shown again: what was written while it
    /// was hidden stays with the members, and they are told anew. A wall with its own flag was public all along. The entry
    /// has no person as its actor (the Ghost row). The caller saves.
    /// </summary>
    /// <param name="db">The gym service's context.</param>
    /// <param name="gymId">The gym that is shown again.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes with the entries added.</returns>
    internal static async Task NoteShownGymAsync(BlocwerkDbContext db, Guid gymId, CancellationToken ct)
    {
        var walls = await ThroughGymAlone(db, gymId).Select(w => w.Id).ToListAsync(ct);
        db.ActivityLog.AddRange(walls.Select(id => new ActivityLogEntry
        {
            WallId = id, UserId = GhostUser.Id, Type = ActivityType.WallMadePublic, Timestamp = DateTimeOffset.UtcNow,
        }));
    }

    /// <summary>
    /// The read grant for <paramref name="wallId"/> on a public-only context: <see cref="WallReadGrantKind.Public"/> when the
    /// wall is public, otherwise a refusal. A context that is not stamped <see cref="BlocwerkDbContext.PublicOnly"/> never
    /// gets one, so the grant cannot be had by accident.
    /// </summary>
    /// <param name="db">A context from <c>PublicOnlyDbContextFactory</c>.</param>
    /// <param name="wallId">The wall asked for.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The grant or a refusal; the same refusal for a wall that is missing and one that is private.</returns>
    public static async Task<WallReadGrant> GrantAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct = default)
    {
        if (!db.PublicOnly)
        {
            return WallReadGrant.Denied(wallId);
        }

        return await db.Walls.OnlyPublic().AnyAsync(w => w.Id == wallId, ct)
            ? new WallReadGrant(WallReadGrantKind.Public, wallId)
            : WallReadGrant.Denied(wallId);
    }
}
