// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Services.DeviceWrites;
using Blocwerk.Core.Tests.Grades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>The app's calls on a boulder's grade: votes, their discussion, and the older proposal routes.</summary>
public sealed class GradeAnswersTests
{
    [Fact]
    public async Task TheVoteRoutes_AnswerTheVotes()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var anna = await s.ClimberAsync("anna");
        var votes = s.As(anna);
        h.ActingUser = h.Owner;
        await using var host = await AnswerHost.StartAsync(h, services => services
            .AddSingleton(h.BoulderService)
            .AddSingleton<IGradeVoteService>(votes));
        var route = $"/api/v1/walls/{h.WallId}/boulders/{s.BoulderId}/grade-vote";
        const string Vote = """{"grade":"6B","setGradeSeen":"6A"}""";

        h.ActingUser = anna;
        await host.AnswersAsDescribedAsync("PUT", route, Vote);
        await host.AnswersAsDescribedAsync("GET", route);
        await host.AnswersAsDescribedAsync("DELETE", route);
        await host.AnswersAsDescribedAsync("PUT", route, Vote);
        h.ActingUser = s.Setter;
        await host.AnswersAsDescribedAsync(
            "POST",
            $"{route}/decide",
            """{"action":"keep","setGradeSeen":"6A","votesSeen":[{"grade":"6B","count":1}]}""");
    }

    [Fact]
    public async Task TheDiscussionRoutes_AnswerTheThread()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var anna = await s.ClimberAsync("anna");
        await s.VoteAsync(anna, "6B");
        var threads = s.Discussions(anna);
        h.ActingUser = h.Owner;
        await using var host = await AnswerHost.StartAsync(h, services => services
            .AddSingleton(h.BoulderService)
            .AddSingleton<IGradeDisputeThreadService>(threads));
        var route = $"/api/v1/walls/{h.WallId}/boulders/{s.BoulderId}/grade-discussion";

        h.ActingUser = anna;
        await host.AnswersAsDescribedAsync("POST", route, """{"text":"Harder."}""");
        await host.AnswersAsDescribedAsync("POST", route, """{"text":"Much harder."}""");
        await host.AnswersAsDescribedAsync("GET", route);
        Guid message;
        await using (var db = h.CreateContext())
        {
            message = await db.GradeDiscussionMessages.Where(m => m.Text == "Harder.").Select(m => m.Id).SingleAsync();
        }

        await host.AnswersAsDescribedAsync("DELETE", $"{route}/messages/{message}");
    }

    [Fact]
    public async Task TheProposalRoutes_AnswerTheProposalsState()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var anna = await s.ClimberAsync("anna");
        h.ActingUser = h.Owner;
        await using var host = await AnswerHost.StartAsync(h, services => services
            .AddSingleton(h.BoulderService)
            .AddSingleton(new DeviceWriteReceiptService(h.DbContextFactory)));
        var route = $"/api/v1/walls/{h.WallId}/boulders/{s.BoulderId}/grade-proposal";

        h.ActingUser = anna;
        await host.AnswersAsDescribedAsync("POST", route, $$"""{"grade":"7A","clientRequestId":"{{Guid.NewGuid()}}"}""");
        await host.AnswersAsDescribedAsync("GET", route);
        var proposal = await VoteIdAsync(h, s, anna);
        h.ActingUser = s.Setter;
        await host.AnswersAsDescribedAsync("POST", $"{route}/{proposal}/accept", """{"expectedGrade":"7A"}""");

        h.ActingUser = anna;
        await host.AnswersAsDescribedAsync("POST", route, """{"grade":"6C"}""");
        proposal = await VoteIdAsync(h, s, anna);
        h.ActingUser = s.Setter;
        await host.AnswersAsDescribedAsync("POST", $"{route}/{proposal}/reject");
    }

    private static async Task<Guid> VoteIdAsync(WallTestHarness h, GradeVoteScenario s, User voter)
    {
        await using var db = h.CreateContext();
        return await db.GradeVotes.Where(v => v.BoulderId == s.BoulderId && v.UserId == voter.Id).Select(v => v.Id).SingleAsync();
    }
}
