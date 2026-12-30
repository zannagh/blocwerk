// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>The app's calls that save the caller's hangboard and pull-up sessions.</summary>
public sealed class MyTrainingAnswersTests
{
    private static readonly Guid Id = Guid.NewGuid();

    [Fact]
    public async Task SavedTraining_AnswersAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var training = Substitute.For<ITrainingService>();
        training.SaveHangboardSessionAsync(default, default, default, default, default, default)
            .ReturnsForAnyArgs(MyAnswerSeeds.Hangboard());
        training.SaveHangboardTotalsAsync(default!).ReturnsForAnyArgs(MyAnswerSeeds.Hangboard());
        training.SavePullupSessionAsync(default, default, default, default, default).ReturnsForAnyArgs(MyAnswerSeeds.Pullups());
        training.SavePullupTotalsAsync(default!).ReturnsForAnyArgs(MyAnswerSeeds.Pullups());
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(training));
        var route = "/api/v1/me/training";

        await host.AnswersAsDescribedAsync("POST", $"{route}/hangboard", """{"edgeSizeMm":20,"durationSeconds":35,"sets":5}""");
        await host.AnswersAsDescribedAsync("POST", $"{route}/pullups", """{"repetitions":32,"sets":4}""");
        await host.AnswersAsDescribedAsync(
            "PUT",
            $"{route}/hangboard/by-key/{Id}",
            """{"revision":1,"sets":1,"edgeSizeMm":20,"durationSeconds":7}""");
        await host.AnswersAsDescribedAsync("PUT", $"{route}/pullups/by-key/{Id}", """{"revision":1,"sets":1,"repetitions":8}""");
    }
}
