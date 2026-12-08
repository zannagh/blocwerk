// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Activities;

/// <summary>Deleting a whole activity, which only the user it belongs to can do.</summary>
public interface IActivityDeletionService
{
    /// <summary>
    /// Deletes one of the current user's activities with everything logged in it: attempts and their wall activity
    /// entries, hangboard and pull-up sessions, climbing sessions and imported ascents. False when there is no such
    /// activity of theirs, and always for a kiosk tablet.
    /// </summary>
    Task<bool> DeleteAsync(Guid activityId, CancellationToken ct = default);
}
