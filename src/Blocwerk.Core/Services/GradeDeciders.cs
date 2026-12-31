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
    public static async Task<List<Guid>> SettersAsync(BlocwerkDbContext db, Guid boulderId) =>
        (await SettersOfAsync(db, [boulderId])).TryGetValue(boulderId, out var found) ? found.Setters : [];

    /// <summary>
    /// As <see cref="SettersAsync"/> for several boulders, with each one's wall: a few queries however many boulders,
    /// one more per wall.
    /// </summary>
    /// <param name="db">Any context.</param>
    /// <param name="boulderIds">The boulders.</param>
    /// <returns>By boulder; one that is gone is left out.</returns>
    public static async Task<Dictionary<Guid, (Guid WallId, List<Guid> Setters)>> SettersOfAsync(BlocwerkDbContext db, IReadOnlyCollection<Guid> boulderIds)
    {
        var boulders = await db.Boulders.IgnoreQueryFilters().AsNoTracking().Where(b => boulderIds.Contains(b.Id))
            .Select(b => new
            {
                b.Id,
                b.WallId,
                b.CreatedByUserId,
                Section = db.Walls.IgnoreQueryFilters().Where(w => w.Id == b.WallId && w.Kind == WallKind.Section).Select(w => w.GymId).FirstOrDefault(),
            })
            .ToListAsync();
        var named = boulders.Any(b => b.Section is null)
            ? await db.BoulderSetters.IgnoreQueryFilters().Where(s => boulderIds.Contains(s.BoulderId)).Select(s => new { s.BoulderId, s.UserId }).ToListAsync()
            : [];
        var found = new Dictionary<Guid, (Guid, List<Guid>)>();
        foreach (var wall in boulders.GroupBy(b => (b.WallId, b.Section)))
        {
            if (wall.Key.Section is { } gymId)
            {
                var staff = await StaffAsync(db, gymId);
                foreach (var boulder in wall)
                {
                    found[boulder.Id] = (wall.Key.WallId, staff);
                }

                continue;
            }

            var theirs = wall.ToDictionary(b => b.Id, b => named.Where(s => s.BoulderId == b.Id).Select(s => s.UserId).Append(b.CreatedByUserId).ToList());
            var able = await AbleAsync(db, wall.Key.WallId, theirs.Values.SelectMany(v => v).Distinct().ToList());
            foreach (var (boulderId, ids) in theirs)
            {
                found[boulderId] = (wall.Key.WallId, able.Where(ids.Contains).ToList());
            }
        }

        return found;
    }

    private static Task<List<Guid>> StaffAsync(BlocwerkDbContext db, Guid gymId) =>
        db.GymMembers.IgnoreQueryFilters()
            .Where(m => m.GymId == gymId && m.UserId != GhostUser.Id && m.User.DeletedAt == null && m.User.SuspendedAt == null)
            .Select(m => m.UserId)
            .ToListAsync();

    // Those of the people who can still act on the wall.
    private static Task<List<Guid>> AbleAsync(BlocwerkDbContext db, Guid wallId, List<Guid> ids) =>
        db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(u => ids.Contains(u.Id) && u.Id != GhostUser.Id && u.DeletedAt == null && u.SuspendedAt == null)
            .Where(u => db.WallMembers.Any(m => m.WallId == wallId && m.UserId == u.Id && m.Role != WallRole.Guest)
                || db.Walls.Any(w => w.Id == wallId && (w.OwnerId == u.Id || db.GymMembers.Any(g => g.GymId == w.GymId && g.UserId == u.Id))))
            .Select(u => u.Id)
            .ToListAsync();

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
        return Decides(setters, userId, setters.Count == 0 && othersDisagree && await WallAdminGuard.IsWallAdminAsync(db, wallId, userId, CancellationToken.None));
    }

    /// <summary>The rule itself: a setter decides; the wall admins only when none is left.</summary>
    /// <param name="setters">The boulder's <see cref="SettersAsync"/>.</param>
    /// <param name="userId">The person who wants to decide.</param>
    /// <param name="adminAsked">Whether they administer the wall and somebody else asks for that grade.</param>
    /// <returns>Whether they decide.</returns>
    public static bool Decides(IReadOnlyCollection<Guid> setters, Guid userId, bool adminAsked) =>
        setters.Count > 0 ? setters.Contains(userId) : adminAsked;
}
