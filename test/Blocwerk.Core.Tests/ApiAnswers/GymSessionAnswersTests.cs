// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Sessions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>The caller's climbs logged by grade in a gym, and their session there.</summary>
public sealed class GymSessionAnswersTests
{
    private static readonly Guid Id = Guid.NewGuid();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public async Task TheClimbsByGrade_AnswerAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var climb = new GymAscent
        {
            GymId = Id, Grade = "6A", Type = AttemptType.Send, LoggedAt = Now, ClientRequestId = Guid.NewGuid(), ActivityId = Guid.NewGuid(),
        };
        var ascents = Substitute.For<IGymAscentService>();
        ascents.ListMineAsync(default, default, default, default).ReturnsForAnyArgs(new GymAscentPage([climb], 1));
        ascents.LogAsync(default, default, default, default, default, default, default).ReturnsForAnyArgs(climb);
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(ascents));

        await host.AnswersAsDescribedAsync("GET", $"/api/v1/gyms/{Id}/ascents");
        await host.AnswersAsDescribedAsync("POST", $"/api/v1/gyms/{Id}/ascents", """{"grade":"6A","type":"Send"}""");
    }

    [Fact]
    public async Task TheSessionInAGym_AnswersAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var session = Session();
        var sessions = Substitute.For<ISessionService>();
        sessions.StartGymSessionAsync(default, default).ReturnsForAnyArgs(session);
        sessions.KeepSessionAsync(default, default).ReturnsForAnyArgs(new SessionEdit(session));
        sessions.FinishSessionAsync(default, default).ReturnsForAnyArgs(session);
        var progression = Substitute.For<IProgressionService>();
        progression.GetActivityAsync(default).ReturnsForAnyArgs(Detail());
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(sessions).AddSingleton(progression));
        var gym = $"/api/v1/gyms/{Id}/sessions";

        await host.AnswersAsDescribedAsync("POST", gym, "{}");
        await host.AnswersAsDescribedAsync("POST", $"{gym}/{session.Id}/keep");
        await host.AnswersAsDescribedAsync("POST", $"{gym}/{session.Id}/finish");
    }

    // Every field set, also those a gym's session leaves empty, so each nested shape is checked.
    private static ClimbingSession Session() => new()
    {
        WallId = Guid.NewGuid(),
        Wall = new Wall { Name = "Cave" },
        GymId = Id,
        GymName = "Blockhaus",
        StartedAt = Now.AddHours(-1),
        EndedAt = Now,
        ClosesAt = Now.AddHours(1),
        LoggingOpenedAt = Now,
        ActivityId = Guid.NewGuid(),
        Project = new SessionProject(Guid.NewGuid(), Guid.NewGuid(), "Red one", "6A", ["6A"]),
    };

    private static ActivityDetail Detail() => new(
        Guid.NewGuid(),
        DateOnly.FromDateTime(Now.UtcDateTime),
        Now.AddHours(-1),
        60,
        false,
        [new BoulderAttemptSummary("Red one", "6A", AttemptType.Send, 2, 3)],
        [new HangboardSession { EdgeSizeMm = 20, Duration = TimeSpan.FromSeconds(30), Notes = "Easy" }],
        [new PullupSession { Repetitions = 5, Notes = "Easy" }],
        "Cave",
        "Blockhaus",
        5,
        ActivityEffortSource.User,
        ActivityTimeSource.LiveSession,
        4,
        Sessions: [new ActivitySession(Guid.NewGuid(), false, Now.AddHours(-1), Now)]);
}
