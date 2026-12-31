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

    // A shorter name is in too many others to count as part of one.
    private const int ShortName = 4;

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
        if (!appAdmin && draft.ExternalGymId is not null)
        {
            throw new UserFacingException(ExternalGymMessage);
        }

        await EnsureExternalGymAsync(db, draft.ExternalGymId, ct);
        var gym = new Gym
        {
            Name = name, Address = address, Kind = draft.Kind, Latitude = draft.Latitude, Longitude = draft.Longitude,
            ExternalGymId = draft.ExternalGymId, OwnerId = user.Id,
            LookedAtAt = appAdmin ? DateTimeOffset.UtcNow : null, LookedAtById = appAdmin ? user.Id : null,
        };
        await using (var transaction = await LimitLock.HoldNameAsync(db, AddLock, ct))
        {
            if (!appAdmin && await RunningAsync(db, user.Id, ct) >= MaxPerUser)
            {
                throw new GymLimitException();
            }

            // Not said (older apps can't): an app admin adds it, anybody else is asked.
            if (!(draft.AddAnyway ?? appAdmin) && await HasTwinAsync(db, name, address, user.Id, ct))
            {
                throw new GymTwinException();
            }

            db.Gyms.Add(gym);
            db.GymMembers.Add(new GymMember { GymId = gym.Id, UserId = user.Id, Role = GymRole.Admin });
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        logger.LogInformation("Gym {GymId} added by {UserId}", gym.Id, user.Id);
        await TellAdminsAsync(db, gym.Id, user.Id);
        return await ViewOfAsync(db, gym, user.Id, GymRole.Admin, ct);
    }

    // The gyms the person runs as their owner, hidden ones too.
    private static Task<int> RunningAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct) =>
        db.Gyms.CountAsync(g => g.OwnerId == userId, ct);

    // A listed gym of the same town whose name holds the new one or is held by it; postcodes are left aside. A short name
    // counts only when it is the same, and so does any name where no town is given. A hidden gym is said only to those
    // who help run it.
    private static Task<bool> HasTwinAsync(BlocwerkDbContext db, string name, string address, Guid userId, CancellationToken ct)
    {
        var (term, town) = (name.ToLowerInvariant(), TownOf(address));
        var within = term.Length >= ShortName;
        var listed = db.Gyms.Where(g => !g.IsHidden || g.Members.Any(m => m.UserId == userId));
        return town.Length == 0
            ? listed.AnyAsync(g => g.Name.ToLower() == term, ct)
            : listed.AnyAsync(
                g => g.Address.ToLower().Contains(town)
                    && (g.Name.ToLower() == term
                        || (within && g.Name.ToLower().Contains(term))
                        || (g.Name.Length >= ShortName && term.Contains(g.Name.ToLower()))),
                ct);
    }

    // The last part of the address that still says something once words with digits (postcodes, house numbers) are gone.
    private static string TownOf(string address) => address.ToLowerInvariant().Split(',').Reverse()
        .Select(part => string.Join(' ', part.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(word => !word.Any(char.IsDigit))))
        .FirstOrDefault(part => part.Length > 0) ?? string.Empty;

    // The gym is saved: a caller who goes away now must not keep it from the app admins.
    private async Task TellAdminsAsync(BlocwerkDbContext db, Guid gymId, Guid addedBy)
    {
        if (push is not null)
        {
            await push.NotifyGymAddedAsync((await ContentReportService.AppAdminIdsAsync(db, CancellationToken.None)).Where(id => id != addedBy).ToList(), gymId);
        }
    }
}
