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

/// <summary>The app's calls on the caller's sessions and climbs logged by grade.</summary>
public sealed class MySessionAnswersTests
{
    private static readonly Guid Id = Guid.NewGuid();

    [Fact]
    public async Task ALiveSession_AnswersAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var sessions = Sessions(h.WallId);
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(sessions));

        await host.AnswersAsDescribedAsync("POST", "/api/v1/me/sessions", $$"""{"wallId":"{{h.WallId}}"}""");
        await host.AnswersAsDescribedAsync("POST", "/api/v1/me/sessions/grades", "{}");
        await host.AnswersAsDescribedAsync("GET", "/api/v1/me/sessions/active");
        await host.AnswersAsDescribedAsync("GET", "/api/v1/sessions/active");
        await host.AnswersAsDescribedAsync("PUT", $"/api/v1/me/sessions/{Id}/project", $$"""{"boulderId":"{{Id}}"}""");
        await host.AnswersAsDescribedAsync("POST", $"/api/v1/me/sessions/{Id}/keep");
    }

    [Fact]
    public async Task ASessionThatIsOver_AnswersAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var sessions = Sessions(h.WallId);
        var progression = Substitute.For<IProgressionService>();
        progression.GetActivityAsync(default).ReturnsForAnyArgs(MyAnswerSeeds.Detail());
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(sessions).AddSingleton(progression));

        await host.AnswersAsDescribedAsync(
            "POST",
            "/api/v1/me/sessions/past",
            """{"startedAt":"2026-12-29T18:00:00+01:00","minutes":60}""");
        await host.AnswersAsDescribedAsync("POST", $"/api/v1/me/sessions/{Id}/finish");
    }

    [Fact]
    public async Task ClimbsByGrade_AnswerAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var ascent = new GymAscent
        {
            GymId = Guid.NewGuid(),
            Grade = "6A",
            Type = AttemptType.Send,
            ClientRequestId = Id,
            ActivityId = Id,
        };
        var ascents = Substitute.For<IGymAscentService>();
        ascents.ListWithoutGymAsync(default, default, default).ReturnsForAnyArgs(new GymAscentPage([ascent], 1));
        ascents.LogAsync(default, default, default, default, default, default, default).ReturnsForAnyArgs(ascent);
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(ascents));

        await host.AnswersAsDescribedAsync("GET", "/api/v1/me/grade-ascents");
        await host.AnswersAsDescribedAsync("POST", "/api/v1/me/grade-ascents", """{"grade":"6A","type":"Send"}""");
    }

    private static ISessionService Sessions(Guid wallId)
    {
        var session = MyAnswerSeeds.Session(wallId);
        var sessions = Substitute.For<ISessionService>();
        sessions.StartSessionAsync(default, default).ReturnsForAnyArgs(session);
        sessions.StartGradeSessionAsync(default).ReturnsForAnyArgs(session);
        sessions.GetActiveSessionAsync().Returns(session);
        sessions.AddPastSessionAsync(default, default, default, default, default).ReturnsForAnyArgs(session);
        sessions.FinishSessionAsync(default, default).ReturnsForAnyArgs(session);
        sessions.SetProjectAsync(default, default).ReturnsForAnyArgs(new SessionEdit(session));
        sessions.KeepSessionAsync(default, default).ReturnsForAnyArgs(new SessionEdit(session));
        return sessions;
    }
}
