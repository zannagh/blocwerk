// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Pages.Sessions;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// The markup of logging by grade: the pad in the climber's scale, the sheet that asks "now or a past session", and the
/// session page of a session in no place.
/// </summary>
public sealed class LogByGradeWebTests
{
    [Theory]
    [InlineData(true, "6B", "V4-")]
    [InlineData(false, "V4-", "6B")]
    public async Task ThePad_ShowsTheGradesOfTheClimbersScaleOnly(bool font, string shown, string hidden)
    {
        var html = await RenderAsync<GradePad>(null, (nameof(GradePad.PreferFont), font));

        Assert.Contains($">{shown}</button>", html);
        Assert.DoesNotContain($">{hidden}</button>", html);
        Assert.DoesNotContain(">Flash</button>", html);
    }

    // The finished HTML, before the page is live: a tap would reach nobody.
    [Fact]
    public async Task ThePad_IsOffAndSaysSo_UntilThePageIsLive()
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new InteractiveHtmlRenderer(services, interactive: false);
        var html = await renderer.RenderAsync<GradePad>(new Dictionary<string, object?>());

        // Which of the two shows is a matter of time: not-ready-until-live.spec.mjs.
        Assert.Contains(">Which grade did you climb?</span>", html);
        Assert.Contains(">Connecting", html);
        Assert.Equal(html.Split("<button").Length, html.Split(" disabled").Length);
    }

    [Fact]
    public async Task TheSheet_WithNoSessionOpen_OffersNowOrAPastSession()
    {
        var html = await RenderAsync<LogByGradeSheet>(null);

        Assert.Contains(">Climbing now</button>", html);
        Assert.Contains("href=\"/session/past\"", html);
        Assert.DoesNotContain("You&#x27;re in a session", html);
    }

    [Fact]
    public async Task TheSheet_WithASessionOnAWall_SaysWhere_AndOffersToEndIt()
    {
        var wallId = Guid.NewGuid();
        var html = await RenderAsync<LogByGradeSheet>(new ClimbingSession { WallId = wallId, Wall = new Wall { Id = wallId, Name = "Garage wall" } });

        Assert.Contains("a session at Garage wall.", html);
        Assert.Contains(">End it and start here</button>", html);
        Assert.DoesNotContain(">Climbing now</button>", html);
    }

    [Fact]
    public async Task TheSheet_WithASessionInNoPlace_LeadsToIt_AndEndsNothing()
    {
        var html = await RenderAsync<LogByGradeSheet>(new ClimbingSession());

        Assert.Contains("href=\"/session\"", html);
        Assert.DoesNotContain(">End it and start here</button>", html);
    }

    [Fact]
    public async Task TheSessionPage_InNoPlace_HasThePad_AndListsItsClimbsInTheClimbersScale()
    {
        var html = await RenderAsync<SessionPage>(new ClimbingSession { StartedAt = DateTimeOffset.UtcNow.AddHours(-1) });

        Assert.Contains(">V8</button>", html);
        Assert.Matches("<span class=\"summary-name\"[^>]*>V4-</span>", html);
        Assert.Contains(">End session</button>", html);
        Assert.DoesNotContain("project", html);
    }

    [Fact]
    public async Task TheSessionPage_OnAWall_HasNoPad()
    {
        var wallId = Guid.NewGuid();
        var html = await RenderAsync<SessionPage>(new ClimbingSession { WallId = wallId, Wall = new Wall { Id = wallId, Name = "Garage wall" } });

        Assert.Contains("Garage wall", html);
        Assert.DoesNotContain("grade-pad", html);
    }

    [Fact]
    public async Task ThePastSession_AsksForStartAndLength_BeforeAnyClimb()
    {
        var html = await RenderAsync<PastSessionPage>(null);

        Assert.Contains("When did you start?", html);
        Assert.Contains("How long?", html);
        Assert.DoesNotContain("grade-pad", html);
    }

    // As somebody who prefers the V scale and logged one 6B without a gym.
    private static async Task<string> RenderAsync<T>(ClimbingSession? live, params (string Name, object? Value)[] parameters)
        where T : IComponent
    {
        var sessions = Substitute.For<ISessionService>();
        sessions.GetActiveSessionAsync().Returns(live);
        var state = new SessionState(sessions);
        await state.RefreshAsync();
        var user = Substitute.For<ICurrentUserService>();
        user.GetCurrentUserAsync().Returns(new User { Identifier = "climber", PreferFontGrades = false });
        var ascents = Substitute.For<IGymAscentService>();
        ascents.ListWithoutGymAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new GymAscentPage([new GymAscent { WithoutGym = true, Grade = "6B", Type = AttemptType.Send, LoggedAt = DateTimeOffset.UtcNow }], null));

        await using var services = new ServiceCollection().AddLogging()
            .AddSingleton(sessions).AddSingleton(state).AddSingleton(user).AddSingleton(ascents)
            .AddSingleton(Substitute.For<IAttemptService>()).AddSingleton(Substitute.For<IGymService>()).AddSingleton(Substitute.For<IWallService>())
            .AddSingleton(Substitute.For<IJSRuntime>())
            .AddSingleton<NavigationManager>(new StubNavigation())
            .BuildServiceProvider();
        await using var renderer = new InteractiveHtmlRenderer(services);
        return await renderer.RenderAsync<T>(parameters.ToDictionary(p => p.Name, p => p.Value));
    }

    private sealed class StubNavigation : NavigationManager
    {
        public StubNavigation() => Initialize("https://blocwerk.test/", "https://blocwerk.test/session");
    }
}
