// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <summary>
/// Puts a wall that is being created into a gym: the only place that sets <see cref="Wall.GymId"/> (a guard test fails
/// when another one does). A gym's wall is public whatever its own flag says and the gym's admins run it, so its owner,
/// the person creating it, confirms the same checklist as for making a wall public. An existing wall never moves in.
/// </summary>
/// <param name="GymId">The gym.</param>
/// <param name="Confirmed">What the owner confirmed.</param>
public sealed record GymWallPlacement(Guid GymId, PublicWallChecklist Confirmed)
{
    /// <summary>The refusal while the installation's public walls are switched off.</summary>
    public const string SwitchedOff = "A gym's walls are public, and public walls are switched off on this server.";

    /// <summary>The refusal for a hidden gym.</summary>
    public const string HiddenGym = "This gym is hidden, so no wall can be added to it now.";

    /// <summary>Checks everything and marks <paramref name="wall"/> as the gym's; the caller saves it with the wall.</summary>
    /// <param name="db">The context the wall is added to.</param>
    /// <param name="wall">The new wall, not saved yet.</param>
    /// <param name="publicWalls">Whether this installation runs public walls.</param>
    /// <param name="ct">Cancellation.</param>
    /// <exception cref="UnauthorizedAccessException">The owner does not help run the gym, or is suspended.</exception>
    /// <exception cref="UserFacingException">Public walls are off, the gym is hidden or a point is not confirmed.</exception>
    internal async Task ApplyAsync(BlocwerkDbContext db, Wall wall, PublicWallsSwitch publicWalls, CancellationToken ct)
    {
        var gym = await db.Gyms.IgnoreQueryFilters().AsNoTracking()
            .Where(g => g.Id == GymId && g.Members.Any(m => m.UserId == wall.OwnerId))
            .Select(g => new { g.IsHidden })
            .FirstOrDefaultAsync(ct);
        if (gym is null || !await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Id == wall.OwnerId && u.DeletedAt == null && u.SuspendedAt == null, ct))
        {
            throw new UnauthorizedAccessException($"User {wall.OwnerId} may not add a wall to gym {GymId}.");
        }

        if (!publicWalls.Enabled)
        {
            throw new UserFacingException(SwitchedOff);
        }

        if (gym.IsHidden)
        {
            throw new UserFacingException(HiddenGym);
        }

        if (!Confirmed.IsComplete)
        {
            throw new UserFacingException(PublicWallService.ChecklistRefusal);
        }

        wall.GymId = GymId;
        db.ActivityLog.Add(new ActivityLogEntry
        {
            WallId = wall.Id, UserId = wall.OwnerId, Type = ActivityType.WallMadePublic, Timestamp = DateTimeOffset.UtcNow,
        });
    }
}
