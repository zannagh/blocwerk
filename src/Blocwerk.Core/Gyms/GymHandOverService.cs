// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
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

    /// <summary>The most entries of a gym's log that are shown.</summary>
    public const int LogLimit = 50;

    private const string From = "from ";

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
        var rows = await db.Gyms.AsNoTracking().Include(g => g.Owner)
            .Where(g => g.Name.ToLower().Contains(term)).OrderBy(g => g.Name).ThenBy(g => g.Id).Take(Limit).ToListAsync(ct);
        var ids = rows.ConvertAll(g => g.Id);
        var helpers = await db.GymMembers.IgnoreQueryFilters().Where(m => ids.Contains(m.GymId) && m.UserId != m.Gym.OwnerId)
            .GroupBy(m => m.GymId).Select(m => new { m.Key, Count = m.Count() }).ToDictionaryAsync(m => m.Key, m => m.Count, ct);
        return rows.ConvertAll(g => new GymHandOverGym(
            g.Id, g.Name, g.Address, g.IsHidden, g.Owner.DeletedAt is null ? g.Owner.Name : null, helpers.GetValueOrDefault(g.Id)));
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
    public async Task<IReadOnlyList<GymLogView>> LogAsync(Guid gymId, CancellationToken ct = default)
    {
        await using var db = await OpenAsync(ct);
        var entries = await db.GymLog.AsNoTracking().Where(e => e.GymId == gymId && e.Type != GymLogType.BoulderArchived)
            .OrderByDescending(e => e.Timestamp).ThenBy(e => e.Id).Take(LogLimit).ToListAsync(ct);

        // Past the hidden-accounts filter, as the names in the search: an app admin reads who it was.
        var people = entries.SelectMany(e => new[] { e.ActorId, e.SubjectUserId, FormerOf(e) }).OfType<Guid>().Distinct().ToList();
        var names = (await db.Users.IgnoreQueryFilters().AsNoTracking().Where(u => people.Contains(u.Id) && u.DeletedAt == null).ToListAsync(ct))
            .Where(u => !GhostUser.Is(u.Id)).ToDictionary(u => u.Id, u => u.Name);
        string? Name(Guid? id) => id is { } known ? names.GetValueOrDefault(known) : null;
        return entries.ConvertAll(e => new GymLogView(e.Id, e.Timestamp, e.Type, Name(e.ActorId), Name(e.SubjectUserId), Name(FormerOf(e)), e.Details, e.Type == GymLogType.SectionReset && e.ActorId == Guid.Empty));
    }

    /// <inheritdoc />
    public async Task<int> HandOverAsync(Guid gymId, Guid userId, bool alone = false, CancellationToken ct = default, bool demoteOthers = false, bool tellNewMaintainer = true)
    {
        var outcome = await gyms.HandOverAsync(gymId, userId, alone, ct, demoteOthers);
        if (push is not null && outcome.NewMaintainer && tellNewMaintainer)
        {
            await push.NotifyGymHandedOverAsync(userId, gymId);
        }

        if (push is not null && outcome.LostRole.Count > 0)
        {
            await push.NotifyGymRoleEndedAsync(gymId, outcome.LostRole);
        }

        if (push is not null && outcome.Demoted is { Count: > 0 } demoted)
        {
            await push.NotifyGymDemotedAsync(gymId, demoted);
        }

        return outcome.LostRole.Count;
    }

    /// <inheritdoc />
    public Task<GymRemovalPreview> PreviewDeleteAsync(Guid gymId, CancellationToken ct = default) => gyms.PreviewDeleteAsync(gymId, ct);

    /// <inheritdoc />
    public Task DeleteAsync(Guid gymId, string typedName, bool removeNames, CancellationToken ct = default) =>
        gyms.DeleteAsync(gymId, typedName, ct, removeNames);

    /// <inheritdoc />
    public Task SetHiddenAsync(Guid gymId, bool hidden, CancellationToken ct = default) => gyms.SetHiddenAsync(gymId, hidden, ct);

    // GymService.HandOverAsync keeps who ran the gym before as "from <id>".
    private static Guid? FormerOf(GymLogEntry entry) =>
        entry.Type == GymLogType.HandedOver && entry.Details?.StartsWith(From, StringComparison.Ordinal) == true
            && Guid.TryParse(entry.Details[From.Length..], out var id) ? id : null;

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
