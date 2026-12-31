// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Blocwerk.Core.Gyms.Plan;

/// <inheritdoc />
public sealed partial class SettingPlanService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    TimeProvider? clock = null,
    IKioskContext? kiosk = null) : ISettingPlanService
{
    /// <summary>The refusal for anybody who does not run the gym, and for a section that is not one of its own.</summary>
    public const string NotAllowed = "You can't change the setting plan of this gym.";

    /// <summary>The refusal of today or a day in the past.</summary>
    public const string DayMessage = "Pick a day after today.";

    /// <summary>The refusal of a first date without a time zone, and of a name the server does not know.</summary>
    public const string ZoneMessage = "Please pick the gym's time zone.";

    private readonly TimeProvider clock = clock ?? TimeProvider.System;

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> SetAsync(
        Guid gymId, IReadOnlyCollection<Guid> sectionIds, DateOnly day, TimeOnly? finishBy = null, string? timeZoneId = null,
        CancellationToken ct = default)
    {
        var (db, transaction, userId) = await OpenAsync(gymId, ct);
        await using var held = db;
        await using var open = transaction;
        var gym = await db.Gyms.SingleAsync(g => g.Id == gymId, ct);
        var zone = SettingPlanTime.Zone(timeZoneId ?? gym.TimeZoneId) ?? throw new UserFacingException(ZoneMessage);
        var today = DateOnly.FromDateTime(SettingPlanTime.Local(clock.GetUtcNow(), zone));
        if (day < today)
        {
            throw new UserFacingException(DayMessage);
        }

        var ids = await SectionsAsync(db, gymId, sectionIds, ct);
        var dropped = await DropPastByZoneAsync(db, gymId, ids, SettingPlanTime.Zone(gym.TimeZoneId), zone, ct);
        gym.TimeZoneId = zone.Id;
        var plans = await db.SectionResetPlans.Where(p => ids.Contains(p.SectionId)).ToDictionaryAsync(p => p.SectionId, ct);
        // Today stays only for a date that is today already and has not come yet: its finishing time may still move.
        if (day == today && (clock.GetUtcNow() >= SettingPlanTime.ResetMoment(day, zone) || ids.Any(id => plans.GetValueOrDefault(id)?.Day != day)))
        {
            throw new UserFacingException(DayMessage);
        }

        foreach (var id in ids)
        {
            if (!plans.TryGetValue(id, out var plan))
            {
                db.SectionResetPlans.Add(plan = new SectionResetPlan { SectionId = id });
            }

            // Another day is told about again.
            plan.NoticeSentAt = plan.Day == day ? plan.NoticeSentAt : null;
            (plan.Day, plan.FinishBy, plan.SetById, plan.SetAt) = (day, finishBy, userId, clock.GetUtcNow());
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return dropped;
    }

    /// <inheritdoc />
    public async Task ClearAsync(Guid gymId, IReadOnlyCollection<Guid> sectionIds, CancellationToken ct = default)
    {
        var (db, transaction, _) = await OpenAsync(gymId, ct);
        await using var held = db;
        await using var open = transaction;
        var ids = await SectionsAsync(db, gymId, sectionIds, ct);
        await db.SectionResetPlans.Where(p => ids.Contains(p.SectionId)).ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);
    }

    /// <inheritdoc />
    public async Task SetUsualFinishAsync(Guid gymId, TimeOnly? finishBy, CancellationToken ct = default)
    {
        var (db, transaction, _) = await OpenAsync(gymId, ct);
        await using var held = db;
        await using var open = transaction;
        (await db.Gyms.SingleAsync(g => g.Id == gymId, ct)).SettingFinishBy = finishBy;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    // Another time zone never makes a date due: one that would be past by it goes, and its section needs a new day.
    private async Task<IReadOnlyList<Guid>> DropPastByZoneAsync(
        BlocwerkDbContext db, Guid gymId, List<Guid> setNow, TimeZoneInfo? before, TimeZoneInfo after, CancellationToken ct)
    {
        if (before is null || before.Id == after.Id)
        {
            return [];
        }

        var now = clock.GetUtcNow();
        var others = await db.SectionResetPlans
            .Where(p => !setNow.Contains(p.SectionId) && db.Walls.IgnoreQueryFilters().Any(w => w.Id == p.SectionId && w.GymId == gymId))
            .ToListAsync(ct);
        var past = others
            .Where(p => SettingPlanTime.ResetMoment(p.Day, after) <= now && SettingPlanTime.ResetMoment(p.Day, before) > now)
            .ToList();
        db.SectionResetPlans.RemoveRange(past);
        return [.. past.Select(p => p.SectionId)];
    }

    private static async Task<List<Guid>> SectionsAsync(BlocwerkDbContext db, Guid gymId, IReadOnlyCollection<Guid> sectionIds, CancellationToken ct)
    {
        var ids = sectionIds.Distinct().ToList();
        var found = await db.Walls.IgnoreQueryFilters()
            .CountAsync(w => ids.Contains(w.Id) && w.GymId == gymId && w.Kind == WallKind.Section, ct);
        return found == ids.Count && ids.Count > 0 ? ids : throw new UnauthorizedAccessException(NotAllowed);
    }

    // For who runs the gym, with the gym's lock held: the reset by the plan reads the date under the same lock.
    private async Task<(BlocwerkDbContext Db, IDbContextTransaction Transaction, Guid UserId)> OpenAsync(Guid gymId, CancellationToken ct)
    {
        KioskGuard.EnsureNotKiosk(kiosk, "A gym's setting plan");
        var user = await currentUser.GetCurrentUserAsync();
        TermsGuard.EnsureAccepted(user, kiosk);
        var db = await contexts.CreateDbContextAsync(ct);
        IDbContextTransaction? transaction = null;
        try
        {
            db.CurrentUserId = user.Id;
            if (!await GymClimberAccess.RunsGymAsync(db, gymId, user.Id, ct))
            {
                throw new UnauthorizedAccessException(NotAllowed);
            }

            transaction = await db.Database.BeginTransactionAsync(ct);
            await GymRoleLock.TakeLiveAsync(db, gymId, ct);
            return (db, transaction, user.Id);
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }

            await db.DisposeAsync();
            throw;
        }
    }
}
