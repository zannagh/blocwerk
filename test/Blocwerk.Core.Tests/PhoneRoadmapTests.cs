// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Roadmap;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Core.WhatsNew;
using Blocwerk.Web.Components.Pages.Landing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests;

/// <summary>The roadmap in short on the front page never makes it wait for GitHub.</summary>
public sealed class PhoneRoadmapTests
{
    private static readonly RoadmapData Data = new([], [new RoadmapMilestone("Website 2.0", null, false, null)]);

    [Fact]
    public async Task ASourceThatDoesNotAnswer_LeavesOnlyTheLink_AndItsLateAnswerServesTheNextVisitor()
    {
        var source = new Source();
        await using var services = Services(source);

        var first = await RenderAsync(services);
        Assert.Contains("href=\"/roadmap\"", first, StringComparison.Ordinal);
        Assert.DoesNotContain("lp-lanes", first, StringComparison.Ordinal);

        source.Answer.SetResult(Data);
        Assert.Contains("lp-lanes", await RenderAsync(services), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhatIsKeptIsShownAtOnce_WhileTheSourceIsSilentAgain()
    {
        var source = new Source();
        source.Answer.SetResult(Data);
        await using var services = Services(source);
        await RenderAsync(services);

        source.Answer = new TaskCompletionSource<RoadmapData?>();
        Assert.Contains("lp-lanes", await RenderAsync(services), StringComparison.Ordinal);
    }

    private static ServiceProvider Services(Source source)
    {
        var settings = new BlocwerkSettings(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Blocwerk:OfficialInstance"] = "true" })
            .Build());
        return new ServiceCollection()
            .AddLogging()
            .AddSingleton(settings)
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IRoadmapService>(source)
            .AddSingleton<IReleaseNotesService>(new NoReleases())
            .AddSingleton<FrontPageRoadmap>()
            .BuildServiceProvider();
    }

    // Three seconds is far above the wait the page allows itself, and under the source's own time limit.
    private static async Task<string> RenderAsync(ServiceProvider services)
    {
        await using var renderer = new InteractiveHtmlRenderer(services);
        return await renderer.RenderAsync<PhoneRoadmap>([]).WaitAsync(TimeSpan.FromSeconds(3));
    }

    private sealed class Source : IRoadmapService
    {
        public TaskCompletionSource<RoadmapData?> Answer { get; set; } = new();

        public string Repository => ReleaseNotesOptions.DefaultRepository;

        public Task<RoadmapData?> GetAsync(CancellationToken cancellationToken = default) => Answer.Task;
    }

    private sealed class NoReleases : IReleaseNotesService
    {
        public Task<ReleaseFeed> GetAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ReleaseFeed([], false, "https://github.com", "https://github.com"));
    }
}
