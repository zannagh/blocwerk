// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Activities;
using Blocwerk.Core.Services.Health;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>The app's calls on the caller's activities, progression and Apple Health switch.</summary>
public sealed class MyActivityAnswersTests
{
    private static readonly Guid Id = Guid.NewGuid();
    private static readonly DateOnly Day = new(2026, 12, 29);
    private static readonly DateTimeOffset Start = new(2026, 12, 29, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task OnesProgression_AnswersAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var progression = Progression();
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(progression));

        await host.AnswersAsDescribedAsync("GET", "/api/v1/me/progression");
        await host.AnswersAsDescribedAsync("PATCH", "/api/v1/me/progression", """{"windowDays":30,"groupBy":"Week"}""");
        await host.AnswersAsDescribedAsync("GET", "/api/v1/me/activity-grid");
        await host.AnswersAsDescribedAsync("GET", "/api/v1/me/days/2026-12-29");
    }

    [Fact]
    public async Task OnesActivities_AnswerAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var progression = Progression();
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(progression));
        var activity = $"/api/v1/me/activities/{Id}";

        await host.AnswersAsDescribedAsync("GET", "/api/v1/me/activities");
        await host.AnswersAsDescribedAsync("PATCH", activity, """{"durationMinutes":60}""");
        await host.AnswersAsDescribedAsync("PUT", $"{activity}/effort", """{"effort":5}""");
        await host.AnswersAsDescribedAsync("PUT", $"{activity}/rating", """{"rating":3}""");
    }

    [Fact]
    public async Task HealthAndEffort_AnswerAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var health = Health(h.Owner.Id);
        var effort = Substitute.For<IEffortStatisticsService>();
        effort.GetAsync(default).ReturnsForAnyArgs(new EffortStatistics(
            60, ProgressionGroupBy.Week, 5.5, 300, 1, 2, 1, [new EffortPeriod(Day, Day.AddDays(6), "Week 53", 5.5, 300, 1, 2)]));
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(health).AddSingleton(effort));

        await host.AnswersAsDescribedAsync("GET", "/api/v1/me/effort-statistics");
        await host.AnswersAsDescribedAsync("GET", "/api/v1/me/activities/sync?since=2026-12-01T00:00:00Z");
        await host.AnswersAsDescribedAsync("GET", "/api/v1/me/health");
        await host.AnswersAsDescribedAsync("PUT", "/api/v1/me/health", """{"enabled":true}""");
        await host.AnswersAsDescribedAsync("PUT", "/api/v1/me/health/ratings-count", """{"enabled":true}""");
    }

    private static IProgressionService Progression()
    {
        var progression = Substitute.For<IProgressionService>();
        progression.GetProgressionAsync().Returns(new UserProgression(
            620, "6B", 40, 60, ProgressionGroupBy.Week, [new ProgressionBucket(Day, Day.AddDays(6), "Week 53", 620, "6B", 40, 60)]));
        progression.GetActivitiesAsync().Returns(
            [new ActivitySummary(Id, Day, Start, 60, 2, 1, 1, "Test Wall", "Boulder Hall", 5, ActivityEffortSource.User, 3)]);
        progression.GetActivityAsync(default).ReturnsForAnyArgs(MyAnswerSeeds.Detail());
        progression.GetActivityGridAsync(default).ReturnsForAnyArgs([new DayActivity(Day, 2)]);
        progression.GetDaySummaryAsync(default).ReturnsForAnyArgs(new DaySummary(
            Day,
            [new BoulderAttemptSummary("Red one", "6A", AttemptType.Send, 2, 3)],
            [MyAnswerSeeds.Hangboard()],
            [MyAnswerSeeds.Pullups()],
            TimeSpan.FromMinutes(60)));
        return progression;
    }

    private static IHealthTimeService Health(Guid userId)
    {
        var activity = new Activity
        {
            UserId = userId,
            StartedAt = Start,
            LastEventAt = Start.AddHours(1),
            DurationMinutes = 60,
            Effort = 5,
            EffortSource = ActivityEffortSource.User,
        };
        var health = Substitute.For<IHealthTimeService>();
        health.GetUseAsync(default).ReturnsForAnyArgs(new HealthUse(Start, 1, Start));
        health.SetRatingsCountAsync(default, default).ReturnsForAnyArgs(true);
        health.GetActivitiesAsync(default, default).ReturnsForAnyArgs(
            new HealthSyncPage([new HealthSyncActivity(activity, 60, 2, 1, 1, 3, [SessionSide.App, null])], true));
        return health;
    }
}
