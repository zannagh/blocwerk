// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Linq.Expressions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services;

/// <summary>
/// The activity entries of content an admin removed: who did it and on which boulder, for the wall's members. Whose
/// content it was is left out on purpose, so a removal is not a public reproach.
/// </summary>
internal static class ModerationLog
{
    /// <summary>Gets the entries kept from share-link viewers and the resting tablet.</summary>
    public static Expression<Func<ActivityLogEntry, bool>> NotForOutsiders { get; } =
        a => a.Type != ActivityType.CommentRemoved && a.Type != ActivityType.BetaVideoRemoved;

    /// <summary>
    /// The entry of a removal. The caller adds it to the context <see cref="ModerationRights"/> answered on, which lets an
    /// app admin write it on a wall where they are a guest.
    /// </summary>
    /// <param name="wallId">The wall.</param>
    /// <param name="boulderId">The boulder the content was on.</param>
    /// <param name="adminId">Who removed it.</param>
    /// <param name="type">What was removed.</param>
    /// <returns>The entry, not yet stored.</returns>
    public static ActivityLogEntry Entry(Guid wallId, Guid boulderId, Guid adminId, ActivityType type) =>
        new() { WallId = wallId, BoulderId = boulderId, UserId = adminId, Type = type };
}
