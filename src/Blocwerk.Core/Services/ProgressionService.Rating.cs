// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Helpers;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

public partial class ProgressionService
{
    public async Task UpdateActivityRatingAsync(Guid activityId, int? rating)
    {
        if (rating is { } value && !SessionRatingScale.IsValid(value))
        {
            throw new ArgumentOutOfRangeException(nameof(rating), $"Rating must be {SessionRatingScale.Min} to {SessionRatingScale.Max}.");
        }

        using var op = BlocwerkMetrics.TimeOperation("Activity.UpdateRating");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            var activity = await db.Activities.FirstOrDefaultAsync(a => a.Id == activityId && a.UserId == user.Id)
                ?? throw new InvalidOperationException("Activity not found");

            activity.SessionRating = rating;
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }
}
