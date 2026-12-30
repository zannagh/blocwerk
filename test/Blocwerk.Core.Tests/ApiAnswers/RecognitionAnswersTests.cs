// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture.Scan.Progress;
using Blocwerk.Core.Recognition.Live;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.WallTraining;
using Blocwerk.Core.WallTraining;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>Watching the recognition of a wall's first photo and of a training photo from the app.</summary>
public sealed class RecognitionAnswersTests
{
    [Fact]
    public async Task TheWallsFirstPhoto_AnswersAsDescribed_RunningAndNot()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var previews = new RecognitionPreviews();
        using var searches = new HoldSearchJobs();
        await using var host = await AnswerHost.StartAsync(h, services => services
            .AddSingleton(searches)
            .AddSingleton(previews)
            .AddSingleton(Substitute.For<IScanProgressService>()));
        var route = $"/api/v1/walls/{h.WallId}/standing/recognition";

        Assert.Equal(204, await host.StatusAsync("GET", route));
        await host.AnswersAsDescribedAsync("GET", route);

        using var run = Traced(previews, h.WallId);
        await host.AnswersAsDescribedAsync("GET", route);
        await host.AnswersAsDescribedAsync("GET", $"{route}?attempt={run.Attempt}&since=2");

        Assert.Equal(404, await host.StatusAsync("GET", $"/api/v1/walls/{Guid.NewGuid()}/standing/recognition"));
    }

    [Fact]
    public async Task ATrainingPhoto_AnswersItsOwnerAlone_AsDescribed()
    {
        using var h = new WallTestHarness();
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        s.ActAs(h.Owner);
        var previews = new RecognitionPreviews();
        await using var host = await AnswerHost.StartAsync(h, services => services
            .AddSingleton<ITrainingProjectService>(s.Projects())
            .AddSingleton(previews)
            .AddSingleton(s.Settings));
        using var run = Traced(previews, id);
        var route = $"/api/v1/me/wall-training/projects/{id}/recognition";

        s.ActAs(s.Trainer);
        await host.AnswersAsDescribedAsync("GET", route);

        s.ActAs(h.Owner);
        Assert.Equal(404, await host.StatusAsync("GET", route));
    }

    private static RecognitionPreviewRun Traced(RecognitionPreviews previews, Guid subject)
    {
        var run = previews.Begin(subject);
        run.Detected([new DetectedHold(0.3, 0.4, 0.05, null, 0.9, 0.1, 0.08), new DetectedHold(0.6, 0.5, 0.2, "white", 0.7)], DrawnPhoto.Jpeg());
        var outline = TrainingLabelSamples.Outline(0.3, 0.4);
        run.Outlined([0], [outline with { ShapeHoles = [TrainingLabelSamples.Square(0.01)] }]);
        return run;
    }
}
