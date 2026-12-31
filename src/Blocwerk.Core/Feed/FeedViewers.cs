// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Feed;

/// <summary>
/// The <see cref="FeedViewer"/> a signed-in user gets on a wall, read from the database (never from a cached aggregate).
/// The editors (owner, admin, moderator: <c>WallAdminGuard.EnsureWallEditorAsync</c>) get the Setters audience, because
/// staged update work is narrowed to Setters; plain members get Members. Kiosk tablets never come here: they subscribe
/// with <see cref="FeedViewer.Kiosk"/>.
/// </summary>
public static class FeedViewers
{
    /// <summary>The viewer for <paramref name="userId"/> on <paramref name="wallId"/>, or null when they have no access.</summary>
    public static async Task<FeedViewer?> ForUserAsync(
        BlocwerkDbContext db, Guid wallId, Guid userId, CancellationToken cancellationToken = default)
    {
        // Not a gym's section: its owner's row is the gym's, and gives nothing here (FeedSectionReaders decides there).
        var wall = await db.Walls.IgnoreQueryFilters().AsNoTracking().OnlyBoards()
            .Where(w => w.Id == wallId)
            .Select(w => new
            {
                w.OwnerId,
                Role = w.Members.Where(m => m.UserId == userId).Select(m => (WallRole?)m.Role).FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (wall is null)
        {
            return null;
        }

        // A role in the wall's gym reads as the same role on the wall.
        return wall.OwnerId == userId
            ? FeedViewer.Setter(userId)
            : ForRole(Access.GymWallAccess.Effective(wall.Role, await Access.GymWallAccess.RoleAsync(db, wallId, userId, cancellationToken)), userId);
    }

    /// <summary>The viewer of a member with <paramref name="role"/>, or null for no membership.</summary>
    public static FeedViewer? ForRole(WallRole? role, Guid userId) => role switch
    {
        WallRole.Admin or WallRole.Moderator => FeedViewer.Setter(userId),
        // A guest reads what a member reads.
        WallRole.Member or WallRole.Guest => FeedViewer.Member(userId),
        _ => null,
    };

    /// <summary>
    /// The viewer named by an <c>access.revoked</c> payload's role (a demotion), or null when the role is unknown.
    /// </summary>
    public static FeedViewer? ForRoleName(string? role, Guid userId) =>
        Enum.TryParse<WallRole>(role, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed)
            ? ForRole(parsed, userId)
            : null;

    /// <summary>True when both viewers see the same shared audiences (and member kinds, byline rule and public narrowing) as the same
    /// user. A share-link reader and a public reader are not the same: a stream opened under one grant ends when the caller
    /// now holds the other.</summary>
    public static bool SameAs(this FeedViewer viewer, FeedViewer other) =>
        viewer.UserId == other.UserId && viewer.Audiences.SetEquals(other.Audiences) && viewer.MemberKinds.SetEquals(other.MemberKinds)
        && viewer.IsRestingKiosk == other.IsRestingKiosk && viewer.IsPublicReader == other.IsPublicReader
        && viewer.IsSectionReader == other.IsSectionReader && viewer.RunsGym == other.RunsGym;
}
