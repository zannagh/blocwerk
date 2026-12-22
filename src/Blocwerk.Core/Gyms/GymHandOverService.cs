// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <inheritdoc cref="IGymHandOverService"/>
public sealed class GymHandOverService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    IGymService gyms,
    IPushNotificationService? push = null,
    IKioskContext? kiosk = null) : IGymHandOverService
{
    /// <summary>The most gyms or accounts one search returns.</summary>
    public const int Limit = 20;

    /// <inheritdoc />
    public async Task<IReadOnlyList<GymHandOverGym>> GymsAsync(string? name, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        var term = name?.Trim().ToLowerInvariant() ?? string.Empty;
        if (term.Length < 2)
        {
            return [];
        }

        // Past the hidden-accounts filter, as in the list of requests: an app admin reads who runs the gym.
        var rows = await db.Gyms.IgnoreQueryFilters().AsNoTracking().Include(g => g.Owner)
            .Where(g => g.Name.ToLower().Contains(term)).OrderBy(g => g.Name).ThenBy(g => g.Id).Take(Limit).ToListAsync(ct);
        return rows.Select(g => new GymHandOverGym(g.Id, g.Name, g.Address, g.IsHidden, g.Owner.DeletedAt is null ? g.Owner.Name : null)).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GymHandOverPerson>> PeopleAsync(string? account, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        var term = account?.Trim().ToLowerInvariant() ?? string.Empty;
        if (term.Length == 0)
        {
            return [];
        }

        var rows = await db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(u => u.DeletedAt == null && u.SuspendedAt == null
                && ((u.EmailVerified && u.Email == term) || (u.LoginUsername != null && u.LoginUsername.ToLower() == term)))
            .OrderBy(u => u.Id).Take(Limit).ToListAsync(ct);
        return rows.Select(u => new GymHandOverPerson(u.Id, u.Name, u.CreatedAt)).ToList();
    }

    /// <inheritdoc />
    public async Task HandOverAsync(Guid gymId, Guid userId, CancellationToken ct = default)
    {
        await gyms.HandOverAsync(gymId, userId, ct);
        if (push is not null)
        {
            await push.NotifyGymHandedOverAsync(userId, gymId);
        }
    }

    /// <inheritdoc />
    public Task SetHiddenAsync(Guid gymId, bool hidden, CancellationToken ct = default) => gyms.SetHiddenAsync(gymId, hidden, ct);

    private async Task<BlocwerkDbContext> OpenAsync(CancellationToken ct)
    {
        KioskGuard.EnsureNotKiosk(kiosk, "Handing a gym over");
        var user = await currentUser.GetCurrentUserAsync();
        var db = await contexts.CreateDbContextAsync(ct);
        try
        {
            db.CurrentUserId = user.Id;
            await AppAdminGuard.EnsureAppAdminAsync(db, user.Id, ct);
            return db;
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }
}
