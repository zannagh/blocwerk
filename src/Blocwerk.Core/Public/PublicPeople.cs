// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Public;

/// <summary>
/// The people of a wall for <see cref="VisitorIdentities"/>: its members, each with whether they share their info. Read
/// on an ordinary context, on purpose and here only (a public-only context has no people). Erased and suspended accounts and accounts
/// on the hidden list are left out altogether: they are not even shown under a pseudonym. So is whoever may not be shown
/// under one (<see cref="PublicSharingConsent.MayBeUnnamed"/>).
/// </summary>
public static class PublicPeople
{
    /// <summary>The wall's people.</summary>
    /// <param name="db">An ordinary context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>One entry per member who may be shown at all.</returns>
    public static Task<IReadOnlyList<VisitorPerson>> OfWallAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct) =>
        ReadAsync(db, wallId, null, ct);

    /// <summary>One person of the wall as they are right now, or null when they are not (or no longer) someone a visitor is shown.</summary>
    /// <param name="db">An ordinary context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="userId">The person.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The person, or null.</returns>
    public static async Task<VisitorPerson?> OneAsync(BlocwerkDbContext db, Guid wallId, Guid userId, CancellationToken ct) =>
        (await ReadAsync(db, wallId, userId, ct)).SingleOrDefault();

    private static async Task<IReadOnlyList<VisitorPerson>> ReadAsync(BlocwerkDbContext db, Guid wallId, Guid? only, CancellationToken ct)
    {
        var hidden = db.HiddenAccountIds;
        var members = db.WallMembers.AsNoTracking().Where(m => m.WallId == wallId && (only == null || m.UserId == only)).Select(m => m.UserId);
        var users = db.Users.AsNoTracking().Where(u => members.Contains(u.Id) && u.DeletedAt == null && u.SuspendedAt == null && !hidden.Contains(u.Id));
        var sharing = await PublicSharingConsent.Sharing(db, users).Select(u => u.Id).ToListAsync(ct);
        var unnamed = users.Where(PublicSharingConsent.MayBeUnnamed).Select(u => u.Id);
        var rows = await users
            .Select(u => new { u.Id, u.DisplayName, u.CustomDisplayName, HasAvatar = u.AvatarImage != null, MayBeUnnamed = unnamed.Contains(u.Id) })
            .ToListAsync(ct);
        return rows
            .Where(u => sharing.Contains(u.Id) || u.MayBeUnnamed)
            .Select(u => new VisitorPerson(
                u.Id, string.IsNullOrWhiteSpace(u.CustomDisplayName) ? u.DisplayName : u.CustomDisplayName, sharing.Contains(u.Id), u.HasAvatar))
            .ToList();
    }
}
