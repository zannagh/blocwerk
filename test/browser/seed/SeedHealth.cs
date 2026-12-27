// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Browser.Seed;

/// <summary>Somebody whose app sent two workouts from Apple Health, and who rated a third activity here (health-card.spec).</summary>
internal static class SeedHealth
{
    public static void Add(BlocwerkDbContext db, User user)
    {
        user.HealthSyncSince = DateTimeOffset.UtcNow.AddDays(-20);
        foreach (var days in new[] { 3, 5, 7 })
        {
            var start = DateTimeOffset.UtcNow.AddDays(-days);
            var fromHealth = days != 7;
            db.Activities.Add(new Activity
            {
                UserId = user.Id,
                StartedAt = start,
                LastEventAt = start.AddHours(1),
                HealthStart = fromHealth ? start : null,
                HealthEnd = fromHealth ? start.AddMinutes(75) : null,
                Effort = 7,
                EffortSource = fromHealth ? ActivityEffortSource.Health : ActivityEffortSource.User,
            });
        }
    }

    /// <summary>Somebody whose app sent one workout of yesterday, 90 minutes, nothing ticked (tick-climbs.spec).</summary>
    public static void AddUnticked(BlocwerkDbContext db, User user)
    {
        user.HealthSyncSince = DateTimeOffset.UtcNow.AddDays(-20);
        var start = DateTimeOffset.UtcNow.AddDays(-1);
        db.Activities.Add(new Activity
        {
            UserId = user.Id,
            StartedAt = start,
            LastEventAt = start,
            HealthStart = start,
            HealthEnd = start.AddMinutes(90),
            Effort = 6,
            EffortSource = ActivityEffortSource.Health,
        });
    }
}
