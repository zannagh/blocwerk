// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms.Removal;

/// <summary>What hangs on the gym itself: roles, invitations, bars, claims, requests, maps and preferences go.</summary>
internal static class GymRemovalRows
{
    public static async Task StripAsync(BlocwerkDbContext db, Guid gymId, bool removeNames, ILogger logger, CancellationToken ct)
    {
        await db.GymMembers.IgnoreQueryFilters().Where(x => x.GymId == gymId).ExecuteDeleteAsync(ct);
        await db.GymInvitations.IgnoreQueryFilters().Where(x => x.GymId == gymId).ExecuteDeleteAsync(ct);
        // The gym's row stays, so nothing cascades: its runners are let go by hand.
        await db.GpuRunnerGyms.Where(x => x.GymId == gymId).ExecuteDeleteAsync(ct);
        await db.GymBars.IgnoreQueryFilters().Where(x => x.GymId == gymId).ExecuteDeleteAsync(ct);
        await db.GymClaims.IgnoreQueryFilters().Where(x => x.GymId == gymId).ExecuteDeleteAsync(ct);
        await db.GymRequests.IgnoreQueryFilters().Where(x => x.GymId == gymId).ExecuteDeleteAsync(ct);
        await db.ContentReports.IgnoreQueryFilters().Where(x => x.GymId == gymId).ExecuteDeleteAsync(ct);
        await db.GymPlanPictures.IgnoreQueryFilters().Where(x => x.GymId == gymId).ExecuteDeleteAsync(ct);
        await db.GymPlanVersions.IgnoreQueryFilters().Where(x => x.GymId == gymId).ExecuteDeleteAsync(ct);
        await db.GymPlans.IgnoreQueryFilters().Where(x => x.GymId == gymId).ExecuteDeleteAsync(ct);
        await db.GymFavourites.IgnoreQueryFilters().Where(x => x.GymId == gymId).ExecuteDeleteAsync(ct);
        await db.GymMapFilterMemories.IgnoreQueryFilters().Where(x => x.GymId == gymId).ExecuteDeleteAsync(ct);
        // The level names that the climbers' logs read stay, unless the names go.
        await db.GymGradeLevels.IgnoreQueryFilters()
            .Where(x => x.GymId == gymId && (removeNames || !db.Boulders.IgnoreQueryFilters().Any(b => b.GradeLevelId == x.Id)))
            .ExecuteDeleteAsync(ct);
        // Nobody has a role in it now and it is hidden: so it is nobody's home, and their devices hear of it.
        await HiddenGymHomes.ClearAsync(db, gymId, logger, ct);
        if (removeNames)
        {
            // Its log names sections and boulders.
            await db.GymLog.Where(x => x.GymId == gymId).ExecuteDeleteAsync(ct);
        }
    }

    // The row stays for the logs that name it: everything else it said goes.
    public static void Blank(Gym gym, Guid admin, bool removeNames)
    {
        gym.Name = removeNames ? GymRemovalNames.Gym : gym.Name;
        (gym.Address, gym.Latitude, gym.Longitude, gym.ExternalGymId) = (string.Empty, null, null, null);
        (gym.IsHidden, gym.ClimbersAddBoulders, gym.UsesGradeLevels) = (true, false, gym.UsesGradeLevels && !removeNames);
        (gym.TimeZoneId, gym.SettingFinishBy, gym.OwnerId) = (null, null, GhostUser.Id);
        (gym.RemovedAt, gym.RemovedByUserId, gym.UpdatedAt) = (DateTimeOffset.UtcNow, admin, DateTimeOffset.UtcNow);
    }
}
