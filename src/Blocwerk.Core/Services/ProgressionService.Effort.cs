// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

public partial class ProgressionService
{
    // Others look at a wall's tablet too, and the effort can come from Apple Health.
    private int? ShownEffort(Activity activity) => _kiosk is { IsKiosk: true } ? null : activity.Effort;

    public async Task UpdateActivityEffortAsync(Guid activityId, int? effort)
    {
        if (effort is { } value && !EffortScale.IsValid(value))
        {
            throw new ArgumentOutOfRangeException(nameof(effort), $"Effort must be {EffortScale.Min} to {EffortScale.Max}.");
        }

        using var op = BlocwerkMetrics.TimeOperation("Activity.UpdateEffort");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            var activity = await db.Activities.FirstOrDefaultAsync(a => a.Id == activityId && a.UserId == user.Id)
                ?? throw new InvalidOperationException("Activity not found");

            activity.Effort = effort;
            // Cleared stays cleared: the next Health sync must not fill it again.
            activity.EffortSource = ActivityEffortSource.User;
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }
}
