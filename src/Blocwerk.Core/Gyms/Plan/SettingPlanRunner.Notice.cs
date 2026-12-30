// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms.Plan;

/// <summary>The notice the day before.</summary>
public sealed partial class SettingPlanRunner
{
    private async Task NotifyAsync(SettingPlanDue due, CancellationToken ct)
    {
        await using var db = contexts.CreateDbContext();
        var section = await db.Walls.IgnoreQueryFilters()
            .Where(w => w.Id == due.SectionId && w.IsActive && !w.Gym!.IsHidden)
            .Select(w => new { w.Name }).SingleOrDefaultAsync(ct);
        if (section is null || push is null)
        {
            return;
        }

        var boulders = await db.Boulders.IgnoreQueryFilters().CountAsync(b => b.WallId == due.SectionId && !b.IsArchived, ct);
        var admins = await db.GymMembers.IgnoreQueryFilters()
            .Where(m => m.GymId == due.GymId && m.Role == GymRole.Admin && m.User.DeletedAt == null && m.User.SuspendedAt == null)
            .Select(m => m.UserId).ToListAsync(ct);

        // Claimed right before it is sent: of two looks at once, one gets the row, and a failed read loses nothing.
        var now = clock.GetUtcNow();
        var claimed = await db.SectionResetPlans
            .Where(p => p.SectionId == due.SectionId && p.Day == due.Day && p.NoticeSentAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.NoticeSentAt, now), ct);
        if (claimed == 0)
        {
            return;
        }

        await push.NotifyResetTomorrowAsync(due.GymId, due.SectionId, section.Name, boulders, admins);
    }
}
