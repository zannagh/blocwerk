// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// The write guard of the per-user boulder marks (ratings, favourites, projects): only a member of the boulder's wall may
/// set them. The boulder page already hides the controls from guests; this guards the write path too.
/// </summary>
internal static class BoulderMemberGuard
{
    /// <summary>The refusal's message; the offline action endpoint reads it as a permanent refusal.</summary>
    public const string NotAMember = "Only wall members can do this";

    /// <summary>
    /// Throws unless <paramref name="userId"/> is a member of the wall <paramref name="boulderId"/> is on, or an admin or
    /// moderator of that wall's gym (<see cref="Access.GymWallAccess"/>), or may take part in the section it is in.
    /// </summary>
    public static async Task EnsureMemberAsync(BlocwerkDbContext db, Guid boulderId, Guid userId)
    {
        var wallId = await db.Boulders
            .Where(b => b.Id == boulderId)
            .Select(b => (Guid?)b.WallId)
            .FirstOrDefaultAsync();

        if (wallId == null)
        {
            throw new InvalidOperationException("Boulder not found");
        }

        // A gym's section has no members: there taking part decides, and opens it for the caller's save.
        var isMember = await Access.GymClimberAccess.OpenForBoulderAsync(db, boulderId, userId, Enums.SectionAccess.TakePart)
            || await db.WallMembers.AnyAsync(m => m.WallId == wallId.Value && m.UserId == userId)
            || await Access.GymWallAccess.RoleAsync(db, wallId.Value, userId) is not null;
        await Access.GuestAccess.EnsureNotGuestAsync(db, wallId.Value, userId);

        if (!isMember)
        {
            throw new InvalidOperationException(await ReadsInGymAsync(db, boulderId, userId) ? Access.GymClimberAccess.NotNow : NotAMember);
        }
    }

    /// <summary>
    /// Whether the boulder is in a gym's section and the person may read it, so a refusal to write there may say so. Somebody
    /// who may not read it learns nothing about it.
    /// </summary>
    public static Task<bool> ReadsInGymAsync(BlocwerkDbContext db, Guid boulderId, Guid userId) =>
        Access.GymClimberAccess.OpenForBoulderAsync(db, boulderId, userId, Enums.SectionAccess.Read);
}
