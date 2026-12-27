// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Layout;
using Blocwerk.Web.Components.Pages.Sessions;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The web's red dot: the tab, the line above the tick buttons, and the pages of a past session open for logging.</summary>
public sealed class PastLoggingWebTests
{
    private static readonly Guid GymId = Guid.NewGuid();

    private static readonly ClimbingSession Past = new()
    {
        UserId = Guid.NewGuid(), GymId = GymId, GymName = "Blockhaus", StartedAt = new DateTimeOffset(2026, 12, 19, 9, 0, 0, TimeSpan.Zero),
        EndedAt = new DateTimeOffset(2026, 12, 19, 10, 30, 0, TimeSpan.Zero), AddedAfterwards = true, LoggingOpenedAt = DateTimeOffset.UtcNow,
    };

    [Fact]
    public async Task TheMiddleTab_IsTheRedLoggingDot_WhileAPastSessionIsOpen()
    {
        var html = await RenderAsync<HomeTab>(Past, (nameof(HomeTab.Href), "/home/choose"));

        Assert.Contains("past-logging", html);
        Assert.Contains("href=\"/session/logging\"", html);
        Assert.Contains("aria-label=\"Logging a past session\"", html);
    }

    [Fact]
    public async Task TheTickButtons_AtItsPlace_SendThePastSession_AndSaySo()
    {
        var html = await RenderAsync<BoulderAttemptBar>(Past, (nameof(BoulderAttemptBar.BoulderId), Guid.NewGuid()), (nameof(BoulderAttemptBar.GymId), (Guid?)GymId));

        Assert.Contains("Ticks go to", html);
        Assert.Equal(3, html.Split($"data-bw-past-session=\"{Past.Id}\"").Length - 1);
    }

    [Fact]
    public async Task TheTickButtons_OnABoulderSetAfterThatDay_CountForToday_AndSaySo()
    {
        var html = await RenderAsync<BoulderAttemptBar>(Past, fits: false, (nameof(BoulderAttemptBar.BoulderId), Guid.NewGuid()), (nameof(BoulderAttemptBar.GymId), (Guid?)GymId));

        Assert.Contains("Counts for today, not for", html);
        Assert.Contains("this boulder was not there yet on that day", html);
        Assert.DoesNotContain("Ticks go to", html);
        Assert.DoesNotContain("data-bw-past-session=\"", html.Replace("data-bw-past-session=\"\"", string.Empty));
    }

    [Fact]
    public async Task TheTickButtons_WhileTheCheckHasNotAnswered_SendThePastSession()
    {
        var html = await RenderAsync<BoulderAttemptBar>(Past, fits: null, (nameof(BoulderAttemptBar.BoulderId), Guid.NewGuid()), (nameof(BoulderAttemptBar.GymId), (Guid?)GymId));

        Assert.Contains("Ticks go to", html);
        Assert.DoesNotContain("not there yet", html);
        Assert.DoesNotContain("Counts for today", html);
        Assert.Equal(3, html.Split($"data-bw-past-session=\"{Past.Id}\"").Length - 1);
    }

    [Fact]
    public async Task TheTickButtons_Elsewhere_CountForToday_AndSendNoSession()
    {
        var html = await RenderAsync<BoulderAttemptBar>(Past, (nameof(BoulderAttemptBar.BoulderId), Guid.NewGuid()), (nameof(BoulderAttemptBar.WallId), (Guid?)Guid.NewGuid()));

        Assert.Contains("Counts for today, not for", html);
        Assert.DoesNotContain("data-bw-past-session=\"", html.Replace("data-bw-past-session=\"\"", string.Empty));
    }

    [Fact]
    public async Task ThePastSessionPage_WhileOneIsOpen_LeadsToIt_InsteadOfAskingAgain()
    {
        var html = await RenderAsync<PastSessionPage>(Past);

        Assert.Contains("You are still logging", html);
        Assert.Contains("href=\"/session/logging\"", html);
        Assert.DoesNotContain("When did you start?", html);
    }

    [Fact]
    public async Task TheDotsPage_NamesThePlace_AndOffersFinishLogging()
    {
        var html = await RenderAsync<PastLoggingPage>(Past);

        Assert.Contains("Blockhaus · 1 h 30 min", html);
        Assert.Contains($"href=\"/gyms/{GymId}\"", html);
        Assert.Contains(">Finish logging</button>", html);
    }

    [Fact]
    public async Task TheDotsPage_KeepsTheGradePadClosed_UntilAskedFor_AndSaysTheShortDay()
    {
        var html = await RenderAsync<PastLoggingPage>(Past);

        Assert.Contains("Add by grade", html);
        Assert.Contains("aria-expanded=\"false\"", html);
        Assert.DoesNotContain("id=\"bw-past-grades\"", html);
        Assert.Contains("data-bw-fmt=\"short-day\"", html);
        Assert.DoesNotContain("Change day or length", html);
    }

    private static Task<string> RenderAsync<T>(ClimbingSession? logging, params (string Name, object? Value)[] parameters)
        where T : IComponent => RenderAsync<T>(logging, fits: true, parameters);

    // fits null: the check never answers while the page renders.
    private static async Task<string> RenderAsync<T>(ClimbingSession? logging, bool? fits, params (string Name, object? Value)[] parameters)
        where T : IComponent
    {
        var attempts = Substitute.For<IAttemptService>();
        attempts.FitsPastSessionAsync(default, default).ReturnsForAnyArgs(fits is { } known ? Task.FromResult(known) : new TaskCompletionSource<bool>().Task);
        var sessions = Substitute.For<ISessionService>();
        sessions.GetLoggingSessionAsync().Returns(logging);
        var state = new SessionState(sessions);
        await state.RefreshAsync();
        var user = Substitute.For<ICurrentUserService>();
        user.GetCurrentUserAsync().Returns(new User { Identifier = "climber" });
        await using var services = new ServiceCollection().AddLogging()
            .AddSingleton(sessions).AddSingleton(state).AddSingleton(user)
            .AddSingleton(Substitute.For<IGymService>()).AddSingleton(Substitute.For<IWallService>())
            .AddSingleton(Substitute.For<IProgressionService>()).AddSingleton(Substitute.For<IGymAscentService>())
            .AddSingleton(attempts).AddSingleton(Substitute.For<IJSRuntime>())
            .AddSingleton<NavigationManager>(new StubNavigation())
            .BuildServiceProvider();
        await using var renderer = new InteractiveHtmlRenderer(services);
        return await renderer.RenderAsync<T>(parameters.ToDictionary(p => p.Name, p => p.Value));
    }

    private sealed class StubNavigation : NavigationManager
    {
        public StubNavigation() => Initialize("https://blocwerk.test/", "https://blocwerk.test/session/past");
    }
}
