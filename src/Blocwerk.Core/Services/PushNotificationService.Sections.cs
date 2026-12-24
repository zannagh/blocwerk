// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// How a push speaks of whoever wrote in a gym's section. It never says more than the section's page: a name only for who shares
/// their info. It never says less either: a push that is missing after a block would tell whose the made-up name is.
/// </summary>
public sealed partial class PushNotificationService
{
    public Task NotifyBetaAsync(Guid boulderId, Guid actorId, bool converted = false) =>
        GuardAsync(nameof(NotifyBetaAsync), async db =>
        {
            var wallId = await db.Boulders.Where(b => b.Id == boulderId).Select(b => b.WallId).FirstOrDefaultAsync();
            if (await IsSectionAsync(db, wallId) != converted)
            {
                return;
            }

            await NotifyBoulderTargetedAsync(
                boulderId,
                actorId,
                NotificationType.BetaOnYourBoulder,
                (actor, boulder) => $"{actor} added a beta video to {boulder}.",
                "beta");
        });

    private static async Task<PushNaming> NamingAsync(BlocwerkDbContext db, Guid wallId, Guid actorId, NotificationType type)
    {
        if (!await IsSectionAsync(db, wallId) || await GymSharingConsent.SharesAsync(db, actorId))
        {
            return PushNaming.Named;
        }

        var clipNobodySees = type == NotificationType.BetaOnYourBoulder && !SectionNames.ShowsClipsOfWhoDoesNotShare;
        return !clipNobodySees && await db.Users.Where(GymSharingConsent.MayBeUnnamed).AnyAsync(u => u.Id == actorId) ? PushNaming.Unnamed : PushNaming.Silent;
    }

    // The page of a boulder: in a gym's section it is the gym's, and the section is no wall one could open.
    private static async Task<string> BoulderUrlAsync(BlocwerkDbContext db, Guid wallId, Guid boulderId)
    {
        var gymId = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId && w.Kind == WallKind.Section).Select(w => w.GymId).FirstOrDefaultAsync();
        return gymId is { } gym ? $"/gyms/{gym}/boulders/{boulderId}" : $"/walls/{wallId}/boulders/{boulderId}";
    }

    // Past the wall filter, which leaves every section out.
    private static Task<bool> IsSectionAsync(BlocwerkDbContext db, Guid wallId) =>
        db.Walls.IgnoreQueryFilters().AnyAsync(w => w.Id == wallId && w.Kind == WallKind.Section);
}
