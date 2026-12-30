// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net.Http.Headers;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.DeviceWrites;
using Blocwerk.Core.Tests.Gyms;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>The calls on a boulder of a gym's section (grade votes, discussion, clips), and the reset of a section.</summary>
public sealed class GymBoulderAnswersTests
{
    private static readonly Guid Id = Guid.NewGuid();
    private static readonly GradeLevelName Level = new(Guid.NewGuid(), "Blue");

    [Fact]
    public async Task TheGradeVotes_AnswerAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var w = await SectionKit.WorldAsync(h);
        var label = new GradeLabel("6B", "6B");
        var block = new GradeVoteBlock(
            1, "6A", "6A", true, [new GradeVoteCount("6B", "6B", 2)], label, label, label, label, true, true,
            Levels: new GradeLevelVotes(Level, [new GradeLevelVote(Level.Id, Level.Name, 2)], Level, Level, Level, []));
        var votes = Substitute.For<IGradeVoteService>();
        votes.GetAsync(default, default).ReturnsForAnyArgs([block]);
        await using var host = await StartAsync(h, w, services => services.AddSingleton(votes));
        var route = $"/api/v1/gyms/{w.GymId}/boulders/{w.BoulderId}/grade-vote";

        await host.AnswersAsDescribedAsync("GET", route);
        await host.AnswersAsDescribedAsync("PUT", route, """{"grade":"6B"}""");
        await host.AnswersAsDescribedAsync("DELETE", route);
        await host.AnswersAsDescribedAsync("POST", $"{route}/decide", """{"action":"keep","votesSeen":[]}""");
    }

    [Fact]
    public async Task TheGradeDiscussion_AnswersAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var w = await SectionKit.WorldAsync(h);
        var now = DateTimeOffset.UtcNow;
        var message = new GradeDisputeThreadMessage(Id, Guid.NewGuid(), "Sam", false, true, "Too hard.", now, true, true);
        var threads = Substitute.For<IGradeDisputeThreadService>();
        threads.GetAsync(default, default, default, default)
            .ReturnsForAnyArgs(new GradeDisputeThread(1, false, "6A", now, now, "6B", 1, true, [message]));
        await using var host = await StartAsync(h, w, services => services.AddSingleton(threads));
        var route = $"/api/v1/gyms/{w.GymId}/boulders/{w.BoulderId}/grade-discussion";

        await host.AnswersAsDescribedAsync("GET", route);
        await host.AnswersAsDescribedAsync("POST", route, """{"text":"Too hard."}""");
        await host.AnswersAsDescribedAsync("DELETE", $"{route}/messages/{Id}");
    }

    [Fact]
    public async Task AClip_IsAddedAndDeleted_AsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var w = await SectionKit.WorldAsync(h);
        var videos = new ClimberKit(h, w.Moderator).Videos;
        var settings = new BlocwerkSettings();
        await using var host = await StartAsync(h, w, services => services
            .AddSingleton<IBetaVideoService>(videos)
            .AddSingleton(h.BetaStorage)
            .AddSingleton(settings)
            .AddSingleton(new BetaVideoQuota(h.DbContextFactory, h.CurrentUser, settings))
            .AddSingleton(new DeviceWriteReceiptService(h.DbContextFactory)));
        var route = $"/api/v1/gyms/{w.GymId}/boulders/{w.BoulderId}/beta-videos";

        using var clip = Clip();
        await host.AnswersAsDescribedAsync("POST", $"{route}?clientRequestId={Guid.NewGuid()}", clip);
        var added = Assert.Single(await videos.GetVideosAsync(w.BoulderId));
        await host.AnswersAsDescribedAsync("DELETE", $"{route}/{added.Id}?clientRequestId={Guid.NewGuid()}");
    }

    [Fact]
    public async Task AReset_AnswersAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var w = await SectionKit.WorldAsync(h);
        await using var host = await StartAsync(h, w, _ => { });

        await host.AnswersAsDescribedAsync("POST", $"/api/v1/gyms/{w.GymId}/sections/{w.SectionId}/reset");
    }

    // The sections and boulders are the real ones, as the gym's moderator reads them.
    private static Task<AnswerHost> StartAsync(WallTestHarness h, SectionWorld w, Action<IServiceCollection> more) =>
        AnswerHost.StartAsync(h, services =>
        {
            services.AddSingleton<ISectionBoulderService>(SectionBoulderServiceTests.BouldersAs(h, w.Moderator));
            more(services);
        });

    private static MultipartFormDataContent Clip()
    {
        var part = new ByteArrayContent([0, 0, 0, 24, 1, 2, 3]);
        part.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
        var content = new MultipartFormDataContent { { part, "file", "beta.mp4" } };

        // Reading the length puts the header on the request; the upload refuses one without it.
        Assert.NotNull(content.Headers.ContentLength);
        return content;
    }
}
