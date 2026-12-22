// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// Who may remove a comment or beta video: its author on a wall they can still see (in a gym's section always), any admin
/// (or the owner) of that wall, whoever runs the gym of that section, and an administrator of the installation (also on a wall where they are a guest). A kiosk tablet stays on its
/// own wall: there, only the first two count.
/// </summary>
internal static class ModerationRights
{
    /// <summary>True when <paramref name="actorId"/> may remove content by <paramref name="authorId"/> on the wall.</summary>
    /// <param name="db">A context whose <see cref="BlocwerkDbContext.CurrentUserId"/> is the actor.</param>
    /// <param name="wallId">The wall the content is on.</param>
    /// <param name="authorId">Who wrote or uploaded it.</param>
    /// <param name="actorId">Who wants it gone.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>Whether the removal is allowed.</returns>
    public static async Task<bool> MayRemoveAsync(BlocwerkDbContext db, Guid wallId, Guid authorId, Guid actorId, CancellationToken ct)
    {
        if (await IsInSectionAsync(db, wallId, ct) && db.KioskWallId is null
            && (authorId == actorId || await GymClimberAccess.OpenAsync(db, wallId, actorId, SectionAccess.Manage, ct)))
        {
            return true;
        }

        if (await db.Walls.AnyAsync(w => w.Id == wallId, ct)
            && (authorId == actorId || await WallAdminGuard.IsWallAdminAsync(db, wallId, actorId, ct)))
        {
            return true;
        }

        if (db.KioskWallId is not null || !await AppAdminGuard.IsAppAdminAsync(db, actorId, ct))
        {
            return false;
        }

        // The app-admin right decided it, and it outranks a guest membership of the wall: the removal passes the guest
        // guard on this context.
        db.GuestWritesAllowed = true;
        return true;
    }

    /// <summary>Whether the wall is a gym's section, where <see cref="MayRemoveAsync"/> also decides on one's own.</summary>
    /// <param name="db">Any context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>Whether it is one.</returns>
    public static Task<bool> IsInSectionAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct) =>
        db.Walls.IgnoreQueryFilters().AnyAsync(w => w.Id == wallId && w.Kind == WallKind.Section, ct);

    /// <summary>True when the actor removes someone else's content as an admin, not their own.</summary>
    /// <param name="authorId">Who wrote or uploaded it.</param>
    /// <param name="actorId">Who removes it.</param>
    /// <returns>Whether this is a moderation removal.</returns>
    public static bool IsModeration(Guid authorId, Guid actorId) => authorId != actorId;
}
