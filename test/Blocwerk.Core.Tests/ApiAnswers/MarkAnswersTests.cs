// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>The app's writes of one's own marks on a boulder: attempts, rating, favourite, project and comments.</summary>
public sealed class MarkAnswersTests
{
    [Fact]
    public async Task TheMarkRoutes_AnswerWhatWasStored()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var boulder = await VisitFixture.SeedBoulderAsync(h, h.WallId);
        var projects = new BoulderProjectService(
            h.DbContextFactory,
            h.CurrentUser,
            Substitute.For<IKioskContext>(),
            h.FeedbackService,
            NullLogger<BoulderProjectService>.Instance);
        var comments = new CommentService(h.DbContextFactory, h.CurrentUser, h.ActivityLog, NullLogger<CommentService>.Instance);
        await using var host = await AnswerHost.StartAsync(h, services => services
            .AddSingleton(h.FeedbackService)
            .AddSingleton<IBoulderProjectService>(projects)
            .AddSingleton<ICommentService>(comments)
            .AddSingleton(h.AttemptService));
        string Body(string mark) => $$"""{"boulderId":"{{boulder}}","clientRequestId":"{{Guid.NewGuid()}}",{{mark}}}""";

        await host.AnswersAsDescribedAsync("POST", "/api/v1/me/attempts", Body("\"type\":\"Send\",\"notes\":\"First go\""));
        await host.AnswersAsDescribedAsync("POST", "/api/v1/me/ratings", Body("\"stars\":4"));
        await host.AnswersAsDescribedAsync("DELETE", $"/api/v1/me/ratings/{boulder}");
        await host.AnswersAsDescribedAsync("POST", "/api/v1/me/favorites", Body("\"favorite\":true"));
        await host.AnswersAsDescribedAsync("DELETE", $"/api/v1/me/favorites/{boulder}");
        await host.AnswersAsDescribedAsync("POST", "/api/v1/me/projects", Body("\"project\":true"));
        await host.AnswersAsDescribedAsync("DELETE", $"/api/v1/me/projects/{boulder}");
        await host.AnswersAsDescribedAsync("POST", "/api/v1/me/comments", Body("\"text\":\"Nice heel\""));
        Guid comment;
        await using (var db = h.CreateContext())
        {
            comment = await db.BoulderComments.Select(c => c.Id).SingleAsync();
        }

        await host.AnswersAsDescribedAsync("DELETE", $"/api/v1/me/comments/{comment}");
    }
}
