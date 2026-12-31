// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms.Plan;

/// <summary>
/// One look at all setting plans: resets what is due and tells the gym's admins about tomorrow's. It runs without a
/// person, and may run twice at once or after a long stop.
/// </summary>
public sealed partial class SettingPlanRunner(
    RootDbContextFactory contexts,
    ILogger<SettingPlanRunner> logger,
    IPushNotificationService? push = null,
    TimeProvider? clock = null)
{
    private readonly TimeProvider clock = clock ?? TimeProvider.System;

    /// <summary>Does what is due now. One section that fails leaves the others their turn.</summary>
    public async Task RunAsync(CancellationToken ct = default)
    {
        // With the same look: what a deleted gym held for climbs that are gone by now.
        try
        {
            await using var db = contexts.CreateDbContext();
            await Removal.GymRemovalSweep.RunAsync(db, ct);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            logger.LogError(e, "Sweeping what deleted gyms still held failed; it is tried again");
        }

        foreach (var due in await CandidatesAsync(ct))
        {
            try
            {
                await HandleAsync(due, ct);
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                logger.LogError(e, "The setting plan of section {SectionId} failed; it is tried again", due.SectionId);
            }
        }
    }

    // Tomorrow somewhere is at most two days from the server's day.
    private async Task<List<SettingPlanDue>> CandidatesAsync(CancellationToken ct)
    {
        var latest = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(2);
        await using var db = contexts.CreateDbContext();
        return await (
            from plan in db.SectionResetPlans.AsNoTracking()
            join wall in db.Walls.IgnoreQueryFilters() on plan.SectionId equals wall.Id
            join gym in db.Gyms on wall.GymId equals gym.Id
            where plan.Day <= latest
            select new SettingPlanDue(plan.SectionId, gym.Id, plan.Day, gym.TimeZoneId, plan.NoticeSentAt != null)).ToListAsync(ct);
    }

    private async Task HandleAsync(SettingPlanDue due, CancellationToken ct)
    {
        if (SettingPlanTime.Zone(due.TimeZoneId) is not { } zone)
        {
            logger.LogWarning("Gym {GymId} has a setting plan and no known time zone", due.GymId);
            return;
        }

        var now = clock.GetUtcNow();
        var local = SettingPlanTime.Local(now, zone);
        if (now >= SettingPlanTime.ResetMoment(due.Day, zone))
        {
            await ResetAsync(due, ct);
        }
        else if (!due.Told && due.Day == DateOnly.FromDateTime(local).AddDays(1) && TimeOnly.FromDateTime(local) >= SettingPlanTime.NoticeFrom)
        {
            await NotifyAsync(due, ct);
        }
    }

    // Everything is read again under the gym's lock, and the date goes in the same transaction: so it happens once.
    private async Task ResetAsync(SettingPlanDue due, CancellationToken ct)
    {
        await using var db = contexts.CreateDbContext();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await GymRoleLock.TakeAsync(db, [due.GymId], ct);
        var plan = await db.SectionResetPlans.SingleOrDefaultAsync(p => p.SectionId == due.SectionId, ct);
        var section = await db.Walls.IgnoreQueryFilters()
            .Where(w => w.Id == due.SectionId && w.Kind == WallKind.Section)
            .Select(w => new { w.Name, w.IsActive, w.Gym!.IsHidden, w.Gym.TimeZoneId }).SingleOrDefaultAsync(ct);
        if (plan is null || section is null || SettingPlanTime.Zone(section.TimeZoneId) is not { } zone)
        {
            return;
        }

        var moment = SettingPlanTime.ResetMoment(plan.Day, zone);
        if (clock.GetUtcNow() < moment)
        {
            return;
        }

        // A closed section or a hidden gym is left as it is, and the day is not saved up for later.
        var gone = section.IsActive && !section.IsHidden
            ? await SectionArchiving.ArchiveAsync(db, (due.GymId, due.SectionId, section.Name), Guid.Empty, moment, ct)
            : 0;
        db.SectionResetPlans.Remove(plan);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        logger.LogInformation("Setting plan: section {SectionId} was due, {Count} boulders archived", due.SectionId, gone);
    }
}
