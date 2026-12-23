// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Pages.Sessions;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// A second tap before the page has answered the first does nothing, and a past session sent again keeps its key only with
/// the same times. Driven through the components without a renderer, so private members are reached by reflection.
/// </summary>
public sealed class LogByGradeTapTests
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    [Fact]
    public async Task ASecondTapWhileTheClimbIsSaved_LogsNothing()
    {
        var gate = new TaskCompletionSource<GymAscent>();
        var ascents = Substitute.For<IGymAscentService>();
        ascents.LogAsync(null, null, default).ReturnsForAnyArgs(gate.Task);
        var logger = new GradeLogger();
        Set(logger, "Ascents", ascents);

        var first = Call(logger, "LogAsync", new GradeTick("6B", AttemptType.Send));
        var second = Call(logger, "LogAsync", new GradeTick("6B", AttemptType.Send));
        gate.SetResult(new GymAscent { Grade = "6B" });
        await Task.WhenAll(first, second);

        Assert.Single(ascents.ReceivedCalls());
    }

    [Fact]
    public async Task ASecondTapAfterTheSave_OnButtonsAlreadyGone_LogsNothing()
    {
        var ticks = new List<GradeTick>();
        var pad = new GradePad();
        Set(pad, "OnLog", EventCallback.Factory.Create<GradeTick>(new object(), ticks.Add));
        await Call(pad, "Pick", "6B");

        await Call(pad, "LogAsync", "6B", AttemptType.Send);
        await Call(pad, "LogAsync", "6B", AttemptType.Send);

        Assert.Equal([new GradeTick("6B", AttemptType.Send)], ticks);
    }

    [Fact]
    public async Task ASecondTapOnClimbingNow_StartsOneSession()
    {
        var sessions = Substitute.For<ISessionService>();
        sessions.StartGradeSessionAsync().ReturnsForAnyArgs(new ClimbingSession());
        var sheet = new LogByGradeSheet();
        Set(sheet, "SessionState", new SessionState(sessions));
        Set(sheet, "Navigation", new QuietNavigation());

        await Call(sheet, "StartAsync");
        await Call(sheet, "StartAsync");

        Assert.Single(sessions.ReceivedCalls());
    }

    [Fact]
    public async Task ALongerLength_MovesTheFilledInStart_ButNotAPickedOne()
    {
        var (page, _) = PastPage();
        await Call(page, "FillStartAsync");
        Assert.Equal("90 minutes ago", Get(page, "start"));
        await Call(page, "PickLength", 120);
        Assert.Equal("120 minutes ago", Get(page, "start"));

        await Call(page, "PickStart", new ChangeEventArgs { Value = "2026-12-20T18:00" });
        await Call(page, "PickLength", 180);
        Assert.Equal("2026-12-20T18:00", Get(page, "start"));
    }

    [Fact]
    public async Task ARetry_KeepsItsKey_AndOtherTimesGetANewOne()
    {
        var (page, keys) = PastPage();
        await Call(page, "PickStart", new ChangeEventArgs { Value = "2026-12-20T18:00" });

        await Call(page, "AddAsync");
        await Call(page, "AddAsync");
        await Call(page, "PickLength", 120);
        await Call(page, "AddAsync");

        Assert.Equal(3, keys.Count);
        Assert.Equal(keys[0], keys[1]);
        Assert.NotEqual(keys[1], keys[2]);
    }

    [Fact]
    public async Task UntilTheGymIsRead_NothingIsAdded()
    {
        var (page, keys) = PastPage();
        page.Gym = Guid.NewGuid().ToString();

        await Call(page, "AddAsync");

        Assert.Empty(keys);
    }

    // Every send fails, as if its answer got lost; the keys that were sent are kept.
    private static (PastSessionPage Page, List<Guid?> Keys) PastPage()
    {
        var keys = new List<Guid?>();
        var sessions = Substitute.For<ISessionService>();
        sessions.AddPastSessionAsync(null, default, 0, null).ReturnsForAnyArgs<ClimbingSession>(call =>
        {
            keys.Add(call.ArgAt<Guid?>(3));
            throw new TimeoutException();
        });
        var page = new PastSessionPage();
        Set(page, "Sessions", sessions);
        Set(page, "Js", new BrowserTime());
        return (page, keys);
    }

    private static async Task Call(object component, string method, params object?[] arguments)
    {
        if (component.GetType().GetMethod(method, Members)!.Invoke(component, arguments) is Task running)
        {
            await running;
        }
    }

    private static void Set(object component, string property, object value) =>
        component.GetType().GetProperty(property, Members)!.SetValue(component, value);

    private static object? Get(object component, string field) => component.GetType().GetField(field, Members)!.GetValue(component);

    private sealed class BrowserTime : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            ValueTask.FromResult((TValue)(object)(identifier == "bwTime.localInput" ? $"{args![0]} minutes ago" : "2026-12-20T17:00:00.000Z"));

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            InvokeAsync<TValue>(identifier, args);
    }

    private sealed class QuietNavigation : NavigationManager
    {
        public QuietNavigation() => Initialize("https://blocwerk.test/", "https://blocwerk.test/activity");

        protected override void NavigateToCore(string uri, NavigationOptions options)
        {
        }
    }
}
