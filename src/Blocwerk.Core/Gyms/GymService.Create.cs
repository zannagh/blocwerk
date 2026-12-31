// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms;

/// <summary>Adding a gym: any account, up to <see cref="GymCreationOptions.MaxPerUser"/>; app admins without a limit.</summary>
public sealed partial class GymService
{
    // One lock for every add: the limit counts a person's gyms, and two people may add the same gym at once.
    private const string AddLock = "gym.add";

    private int MaxPerUser => (limits ?? new GymCreationOptions()).MaxPerUser;

    /// <inheritdoc />
    public async Task<bool> MayAddAsync(CancellationToken ct = default)
    {
        try
        {
            var (db, user) = await OpenAsync("Adding a gym", ct);
            await using var held = db;
            return await AppAdminGuard.IsAppAdminAsync(db, user.Id, ct)
                || (MaxPerUser > 0 && await RunningAsync(db, user.Id, ct) < MaxPerUser);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<GymView> CreateAsync(GymDraft draft, CancellationToken ct = default)
    {
        var (name, address) = Validate(draft);
        var (db, user) = await OpenAsync("Adding a gym", ct);
        await using var held = db;
        var appAdmin = await AppAdminGuard.IsAppAdminAsync(db, user.Id, ct);
        if (!appAdmin && MaxPerUser <= 0)
        {
            throw new UnauthorizedAccessException(AppAdminsOnlyMessage);
        }

        TermsGuard.EnsureAccepted(user, kiosk);
        await EnsureExternalGymAsync(db, draft.ExternalGymId, ct);
        var gym = new Gym
        {
            Name = name, Address = address, Kind = draft.Kind, Latitude = draft.Latitude, Longitude = draft.Longitude,
            ExternalGymId = draft.ExternalGymId, OwnerId = user.Id,
        };
        await using (var transaction = await LimitLock.HoldNameAsync(db, AddLock, ct))
        {
            if (!appAdmin && await RunningAsync(db, user.Id, ct) >= MaxPerUser)
            {
                throw new GymLimitException();
            }

            if (!draft.AddAnyway && await HasTwinAsync(db, name, address, user.Id, ct))
            {
                throw new GymTwinException();
            }

            db.Gyms.Add(gym);
            db.GymMembers.Add(new GymMember { GymId = gym.Id, UserId = user.Id, Role = GymRole.Admin });
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        logger.LogInformation("Gym {GymId} added by {UserId}", gym.Id, user.Id);
        await TellAdminsAsync(db, gym.Id, user.Id, ct);
        return await ViewOfAsync(db, gym, user.Id, GymRole.Admin, ct);
    }

    // The gyms the person runs as their owner, hidden ones too.
    private static Task<int> RunningAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct) =>
        db.Gyms.IgnoreQueryFilters().CountAsync(g => g.OwnerId == userId, ct);

    // The create page's own check for similar gyms: the name within the name, the town within the address. A hidden gym
    // is said only to those who help run it.
    private static Task<bool> HasTwinAsync(BlocwerkDbContext db, string name, string address, Guid userId, CancellationToken ct)
    {
        var term = name.ToLowerInvariant();
        var town = address[(address.LastIndexOf(',') + 1)..].Trim().ToLowerInvariant();
        return db.Gyms.AnyAsync(
            g => (!g.IsHidden || g.Members.Any(m => m.UserId == userId))
                && g.Name.ToLower().Contains(term) && g.Address.ToLower().Contains(town),
            ct);
    }

    private async Task TellAdminsAsync(BlocwerkDbContext db, Guid gymId, Guid addedBy, CancellationToken ct)
    {
        if (push is not null)
        {
            await push.NotifyGymAddedAsync((await ContentReportService.AppAdminIdsAsync(db, ct)).Where(id => id != addedBy).ToList(), gymId);
        }
    }
}
