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
    /// <returns>The walls whose flag is set, or that belong to a gym that is not hidden.</returns>
    internal static IQueryable<Wall> MadePublic(this IQueryable<Wall> walls) =>
        walls.Where(w => w.IsPublic || (w.Gym != null && !w.Gym.IsHidden));

    /// <summary>The public walls among <paramref name="walls"/>, also those being updated: their visitors come back after it.</summary>
    /// <param name="walls">The walls to narrow.</param>
    /// <returns>The walls that are public by their flag or their gym.</returns>
    internal static IQueryable<Wall> Flagged(this IQueryable<Wall> walls) => walls.Where(w => w.IsPublic || (w.Gym != null && !w.Gym.IsHidden));

    /// <summary>Whether a wall is public by its flag or its gym, also while it is being updated.</summary>
    /// <param name="db">Any context.</param>
    /// <param name="wallId">The wall.</param>
    /// <returns>True for a public wall.</returns>
    internal static Task<bool> IsFlaggedAsync(BlocwerkDbContext db, Guid wallId) =>
        db.Walls.IgnoreQueryFilters().Flagged().AnyAsync(w => w.Id == wallId);

    /// <summary>
    /// Whether a share link belongs to a public wall. It opens nobody's words or deeds there: a member reads them as a
    /// member, and everybody else on the public page.
    /// </summary>
    /// <param name="db">Any context.</param>
    /// <param name="shareToken">The token of the link.</param>
    /// <returns>True for a public wall's link.</returns>
    internal static Task<bool> IsLinkOfAsync(BlocwerkDbContext db, string shareToken) =>
        db.Walls.IgnoreQueryFilters().SharedWith(shareToken).Flagged().AnyAsync();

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
