// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// The showcase climber's year: two to four days a week, a holiday, a weak month, and some training on the side. What is
/// sent gets harder as the year goes on, so the progression rises.
/// </summary>
internal static class SeedShowcaseYear
{
    public static void Add(BlocwerkDbContext db, Guid userId, Guid wallId, List<Boulder> byGrade)
    {
        var random = new Random(5);
        for (var week = 52; week >= 0; week--)
        {
            // Two weeks away in summer; a month in spring with one day a week.
            if (week is 20 or 19)
            {
                continue;
            }

            var days = week is >= 37 and <= 40 ? 1 : 2 + random.Next(3);
            foreach (var weekday in Enumerable.Range(0, 7).OrderBy(_ => random.Next()).Take(days))
            {
                var ago = (week * 7) + weekday - 3;
                if (ago is < 1 or > 364)
                {
                    continue;
                }

                AddDay(db, userId, wallId, byGrade, ago, random);
            }
        }
    }

    private static void AddDay(BlocwerkDbContext db, Guid userId, Guid wallId, List<Boulder> byGrade, int ago, Random random)
    {
        var start = DateTimeOffset.UtcNow.AddDays(-ago);
        var minutes = 45 + (random.Next(6) * 15);
        var activity = new Activity
        {
            UserId = userId, WallId = wallId, StartedAt = start, LastEventAt = start.AddMinutes(minutes), DurationMinutes = minutes,
            Effort = 4 + random.Next(5), EffortSource = ActivityEffortSource.User,
        };
        db.Activities.Add(activity);
        var top = (int)((1 - (ago / 365.0)) * (byGrade.Count - 10)) + 10;
        var count = 4 + random.Next(6);
        for (var i = 0; i < count; i++)
        {
            db.Attempts.Add(new Attempt
            {
                BoulderId = byGrade[top - 1 - i].Id, UserId = userId, ActivityId = activity.Id,
                Type = i % 4 == 3 ? AttemptType.Flash : AttemptType.Send, Timestamp = start.AddMinutes(8 * i),
            });
        }

        // A hangboard set on some days, pull-ups on others, a little heavier as the months go by.
        if (ago % 5 < 2)
        {
            db.HangboardSessions.Add(new HangboardSession
            {
                UserId = userId, ActivityId = activity.Id, EdgeSizeMm = 20, AdditionalWeightKg = (365 - ago) / 40,
                Duration = TimeSpan.FromSeconds(10), Sets = 5, Timestamp = start.AddMinutes(minutes - 10),
            });
        }
        else if (ago % 5 == 3)
        {
            db.PullupSessions.Add(new PullupSession
            {
                UserId = userId, ActivityId = activity.Id, Repetitions = 6 + ((365 - ago) / 90), Sets = 4,
                Timestamp = start.AddMinutes(minutes - 5),
            });
        }
    }
}
