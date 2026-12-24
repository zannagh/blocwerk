// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// Who decides on a boulder's grade: its setters, the creator included. Only when none of them is left (deleted, suspended,
/// off the wall, a read-only guest, or the Ghost row) do the wall's admins decide, so no proposal stays open for good.
/// In a gym's section the people who run the gym decide: whoever added the boulder there is usually not its setter.
/// </summary>
internal static class GradeDeciders
{
    /// <summary>The boulder's setters who can still act on its wall; in a gym's section whoever runs the gym.</summary>
    /// <param name="db">Any context; the filters are ignored, so a hidden setter still decides on their own boulder.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <returns>Their ids; empty when none is left.</returns>
    public static async Task<List<Guid>> SettersAsync(BlocwerkDbContext db, Guid boulderId)
    {
        var boulder = await db.Boulders.IgnoreQueryFilters().AsNoTracking().Where(b => b.Id == boulderId)
            .Select(b => new { b.WallId, b.CreatedByUserId }).FirstOrDefaultAsync();
        if (boulder is null)
        {
            return [];
        }

        var section = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == boulder.WallId && w.Kind == WallKind.Section).Select(w => w.GymId).FirstOrDefaultAsync();
        if (section is { } gymId)
        {
            return await db.GymMembers.IgnoreQueryFilters()
                .Where(m => m.GymId == gymId && m.UserId != GhostUser.Id && m.User.DeletedAt == null && m.User.SuspendedAt == null)
                .Select(m => m.UserId)
                .ToListAsync();
        }

        var ids = await db.BoulderSetters.IgnoreQueryFilters().Where(s => s.BoulderId == boulderId).Select(s => s.UserId).ToListAsync();
        ids.Add(boulder.CreatedByUserId);
        var wallId = boulder.WallId;
        return await db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(u => ids.Contains(u.Id) && u.Id != GhostUser.Id && u.DeletedAt == null && u.SuspendedAt == null)
            .Where(u => db.WallMembers.Any(m => m.WallId == wallId && m.UserId == u.Id && m.Role != WallRole.Guest)
                || db.Walls.Any(w => w.Id == wallId && (w.OwnerId == u.Id || db.GymMembers.Any(g => g.GymId == w.GymId && g.UserId == u.Id))))
            .Select(u => u.Id)
            .ToListAsync();
    }

    /// <summary>
    /// Whether somebody belongs to the wall and so sees the votes: a member, its owner, or one of its gym's people, who need no
    /// member row. The same people <see cref="SettersAsync"/> takes for setters, a read-only guest besides.
    /// Nobody belongs to a gym's section; there <see cref="Access.GymClimberAccess"/> says who reads.
    /// </summary>
    /// <param name="db">The caller's context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="userId">The person.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>True when they do.</returns>
    public static Task<bool> BelongsAsync(BlocwerkDbContext db, Guid wallId, Guid userId, CancellationToken ct = default) =>
        db.Walls.IgnoreQueryFilters().AnyAsync(
            w => w.Id == wallId && w.Kind == WallKind.Board
                && (w.OwnerId == userId
                    || db.WallMembers.IgnoreQueryFilters().Any(m => m.WallId == wallId && m.UserId == userId)
                    || db.GymMembers.IgnoreQueryFilters().Any(g => g.GymId == w.GymId && g.UserId == userId)),
            ct);

    /// <summary>As <see cref="BelongsAsync"/> without the read-only guest: who is shown that a grade is disputed.</summary>
    /// <param name="db">The caller's context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="userId">The person.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>True when they are.</returns>
    public static Task<bool> SeesMarksAsync(BlocwerkDbContext db, Guid wallId, Guid userId, CancellationToken ct = default) =>
        db.Walls.IgnoreQueryFilters().AnyAsync(
            w => w.Id == wallId && w.Kind == WallKind.Board
                && (w.OwnerId == userId
                    || db.WallMembers.IgnoreQueryFilters().Any(m => m.WallId == wallId && m.UserId == userId && m.Role != WallRole.Guest)
                    || db.GymMembers.IgnoreQueryFilters().Any(g => g.GymId == w.GymId && g.UserId == userId)),
            ct);

    /// <summary>Whether <paramref name="userId"/> decides on the boulder's grade.</summary>
    /// <param name="db">The caller's context.</param>
    /// <param name="wallId">The boulder's wall.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="userId">The person who wants to decide.</param>
    /// <param name="othersDisagree">Whether somebody else's open vote is for another grade (for the one to move to).</param>
    /// <returns>True for a setter; for a wall admin only when no setter is left and somebody else asks for it.</returns>
    public static async Task<bool> MayDecideAsync(BlocwerkDbContext db, Guid wallId, Guid boulderId, Guid userId, bool othersDisagree)
    {
        var setters = await SettersAsync(db, boulderId);
        return setters.Count > 0
            ? setters.Contains(userId)
            : othersDisagree && await WallAdminGuard.IsWallAdminAsync(db, wallId, userId, CancellationToken.None);
    }
}
