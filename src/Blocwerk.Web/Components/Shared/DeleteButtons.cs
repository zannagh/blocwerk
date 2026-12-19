// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// Who sees the delete button on an attempt, comment or beta video of the boulder page (<see cref="BoulderComments"/>,
/// <see cref="BoulderBetaVideos"/>). The services decide (ModerationRights); this only keeps the button where they agree.
/// </summary>
internal static class DeleteButtons
{
    /// <summary>Only a signed-in writer may delete a linked attempt, even for moderators.</summary>
    internal static Guid? OwnAttempt(ActivityLogEntry entry, Guid viewerId, bool readOnly, string? shareToken) =>
        entry.Type == ActivityType.AttemptLogged && string.IsNullOrEmpty(shareToken)
        && Shows(viewerId, entry.UserId, readOnly, canModerate: false) ? entry.AttemptId : null;

    /// <summary>
    /// A moderator of the boulder's wall: its admin (or owner), or an administrator of the installation on their own
    /// device. A kiosk tablet acting for an app admin is not one: the installation's authority stays off the tablet.
    /// </summary>
    internal static bool IsModerator(bool isWallAdmin, IdentityRole role, bool isKiosk) =>
        isWallAdmin || (role == IdentityRole.Admin && !isKiosk);

    /// <summary>
    /// Whether the viewer gets the button: a moderator on anyone's item, anybody else on their own unless read-only (a
    /// guest of the wall). Nobody signed in gets none.
    /// </summary>
    internal static bool Shows(Guid viewerId, Guid? authorId, bool readOnly, bool canModerate) =>
        viewerId != Guid.Empty && (canModerate || (!readOnly && authorId == viewerId));
}
