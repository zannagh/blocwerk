// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Security.Claims;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Roadmap;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Core.WhatsNew;
using Blocwerk.Web.Components.Pages.Landing;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Blocwerk.Core.Tests;

/// <summary>/roadmap when GitHub is down or has nothing for it, and what stays of an answer it gave before.</summary>
public sealed class RoadmapPageTests
{
    private const string Unreachable = "could not be loaded from GitHub";

    [Fact]
    public async Task TheLastGoodAnswerStays_AndAnUnchangedOneIsAskedWithItsTag()
    {
        var clock = new MutableTestClock(new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero));
        var answer = HttpStatusCode.OK;
        var github = new FakeGitHubReleases(request => answer != HttpStatusCode.OK
            ? new HttpResponseMessage(answer)
            : request.RequestUri!.AbsolutePath.EndsWith("/milestones", StringComparison.Ordinal)
                ? FakeGitHubReleases.Json(new[] { new { title = "Website 1.0", state = "open" } }, "\"one\"")
                : FakeGitHubReleases.Json(Array.Empty<object>(), "\"two\""));
        using var service = new GitHubRoadmapService(
            github, Options.Create(new ReleaseNotesOptions()), NullLogger<GitHubRoadmapService>.Instance, clock);
        await service.GetAsync();

        answer = HttpStatusCode.NotModified;
        clock.Advance(TimeSpan.FromHours(2));
        Assert.Single((await service.GetAsync())!.Milestones);
        Assert.Equal(["\"one\"", "\"two\""], github.Requests.Skip(2).Select(r => r.Headers.IfNoneMatch.Single().Tag).Order());

        answer = HttpStatusCode.Forbidden;
        clock.Advance(TimeSpan.FromHours(2));
        Assert.Single((await service.GetAsync())!.Milestones);
        Assert.Equal(6, github.Requests.Count);
    }

    [Fact]
    public async Task WhileGitHubIsDown_ThePageSaysSo_AndLinksThere()
    {
        var html = await RenderAsync(data: null);

        Assert.Contains(Unreachable, html, StringComparison.Ordinal);
        Assert.Contains("https://github.com/zannagh/blocwerk/issues?q=label%3Aroadmap", html, StringComparison.Ordinal);
        Assert.DoesNotContain("rm-strip", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithNoReleaseAndNoItem_ThePageSaysNothingIsPlanned()
    {
        var html = await RenderAsync(new RoadmapData([], []));

        Assert.Contains("Nothing is planned here right now.", html, StringComparison.Ordinal);
        Assert.DoesNotContain(Unreachable, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AReleaseWithoutItems_SaysSo()
    {
        var html = await RenderAsync(new RoadmapData([], [new RoadmapMilestone("Website 2.0", null, false, null)]));

        Assert.Contains("Nothing is listed for this release yet.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Nothing is planned here right now.", html, StringComparison.Ordinal);
    }

    private static async Task<string> RenderAsync(RoadmapData? data)
    {
        var settings = new BlocwerkSettings(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Blocwerk:OfficialInstance"] = "true" })
            .Build());
        var github = new FakeGitHubReleases(_ => FakeGitHubReleases.Json(Array.Empty<object>()));
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(settings)
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IRoadmapService>(new Answer(data))
            .AddSingleton<IReleaseNotesService>(new GitHubReleaseNotesService(
                github, Options.Create(new ReleaseNotesOptions()), NullLogger<GitHubReleaseNotesService>.Instance))
            .AddSingleton<NavigationManager>(new Address())
            .AddSingleton<AuthenticationStateProvider>(new SignedIn())
            .AddSingleton<IKioskContext>(new NoKiosk())

            // "Open the app" only asks it about a visitor, and this reader is signed in.
            .AddSingleton(new GuestWalls(null!, new PublicWallSet(TimeSpan.Zero), null!, settings, NullLogger<GuestWalls>.Instance))
            .BuildServiceProvider();
        await using var renderer = new InteractiveHtmlRenderer(services);
        return await renderer.RenderAsync<LandingRoadmap>([]);
    }

    private sealed class Answer(RoadmapData? data) : IRoadmapService
    {
        public string Repository => ReleaseNotesOptions.DefaultRepository;

        public Task<RoadmapData?> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(data);
    }

    private sealed class Address : NavigationManager
    {
        public Address() => Initialize("http://localhost/", "http://localhost/roadmap");
    }

    private sealed class SignedIn : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
            Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity("test"))));
    }

    private sealed class NoKiosk : IKioskContext
    {
        public bool IsKiosk => false;

        public Guid? KioskWallId => null;

        public Guid? KioskApiKeyId => null;

        public Guid? VisitorWallId => null;

        public DateTimeOffset? VisitorExpiresAt => null;

        public Task InitializeAsync() => Task.CompletedTask;
    }
}
