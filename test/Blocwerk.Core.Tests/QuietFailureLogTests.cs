// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Layout;
using Blocwerk.Web.Components.Pages.Sessions;
using Blocwerk.Web.Components.Pages.Settings;
using Blocwerk.Web.Components.Pages.Walls;
using Blocwerk.Web.Components.Pages.Walls.BoulderPage;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.Components.Shared.ProfilePanes;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Blocwerk.Core.Tests;

/// <summary>A failure a page answers with a general sentence, or with nothing at all, leaves a line in the log.</summary>
public class QuietFailureLogTests
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    private static readonly InvalidOperationException Broken = new("relation Users");

    private readonly User person = new() { Id = Guid.NewGuid(), Identifier = "ada", DisplayName = "Ada", Email = "a@example.org" };
    private readonly ICurrentUserService users = Substitute.For<ICurrentUserService>();
    private readonly IPushNotificationService push = Substitute.For<IPushNotificationService>();
    private readonly ISessionService sessions = Substitute.For<ISessionService>();
    private readonly IAttemptService attempts = Substitute.For<IAttemptService>();
    private readonly IWallPanelService panels = Substitute.For<IWallPanelService>();
    private IJSRuntime js = Substitute.For<IJSRuntime>();

    public QuietFailureLogTests()
    {
        users.GetCurrentUserAsync().ReturnsForAnyArgs(person);
        push.PublicKey.Returns("key");
        push.SaveSubscriptionAsync(default, default!, default!, default!, default).ThrowsAsyncForAnyArgs(Broken);
    }

    [Theory]
    [InlineData("OnHomeWallChange", "main wall")]
    [InlineData("OnPreferFontChange", "grading system")]
    [InlineData("OnGymGradesChange", "gym grades")]
    [InlineData("OnNotificationToggle", "notification settings")]
    [InlineData("OnDeviceSubscribed", "push subscription")]
    public async Task Preferences(string method, string said)
    {
        users.SetHomeWallAsync(default).ThrowsAsyncForAnyArgs(Broken);
        users.SetPreferFontGradesAsync(default).ThrowsAsyncForAnyArgs(Broken);
        users.SetPrefersUsualScaleInGymsAsync(default).ThrowsAsyncForAnyArgs(Broken);
        users.SetNotificationDisabledAsync(default, default).ThrowsAsyncForAnyArgs(Broken);
        var change = new ChangeEventArgs { Value = string.Empty };
        object[] with = method switch
        {
            "OnNotificationToggle" => [default(NotificationType), change],
            "OnDeviceSubscribed" => ["endpoint", "p256dh", "auth", "agent"],
            _ => [change],
        };

        AssertOne(await RunAsync(new ProfilePreferencesPane { Viewer = person }, method, with), LogLevel.Warning, said);
    }

    [Fact]
    public async Task PromptThatCannotSave()
    {
        var lines = await RunAsync(new NotificationPrompt(), "OnDeviceSubscribed", "endpoint", "p256dh", "auth", "agent");

        AssertOne(lines, LogLevel.Warning, "push subscription");
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task PromptThatCannotRefresh(bool pageLeft, int lines)
    {
        js = new ThrowingJsRuntime(pageLeft ? new JSDisconnectedException("gone") : Broken);

        Assert.Equal(lines, (await RunAsync(new NotificationPrompt(), "InitializeAsync")).Count);
    }

    [Theory]
    [InlineData("ShowAsync", "what was logged")]
    [InlineData("RefreshQuietlyAsync", "live session")]
    [InlineData("KeepAsync", "keep session")]
    [InlineData("EndAsync", "end session")]
    public async Task Session(string method, string said)
    {
        var page = new SessionPage();
        await SetSessionAsync(page);

        AssertOne(await RunAsync(page, method), LogLevel.Warning, said);
    }

    [Fact]
    public async Task MiddleTab()
    {
        AssertOne(await RunAsync(new HomeTab { Href = "/" }, "RefreshQuietlyAsync"), LogLevel.Warning, "middle tab");
    }

    [Theory]
    [InlineData("RendersOnCurrentPanelsAsync", false, LogLevel.Warning, "the panels")]
    [InlineData("LoadPanelHoldsAsync", false, LogLevel.Warning, "the panel holds")]
    [InlineData("LoadPanelHoldsAsync", true, LogLevel.Debug, "the panel holds")]
    public async Task BoulderPage(string method, bool notSignedIn, LogLevel level, string said)
    {
        Exception error = notSignedIn ? new UnauthorizedAccessException() : Broken;
        panels.GetPanelsAsync(default).ThrowsAsyncForAnyArgs(error);
        panels.GetPanelHoldsAsync(default, default, default).ThrowsAsyncForAnyArgs(error);
        var logger = new CapturingLogger<BoulderDetail>();
        var route = new LoneBoulderRoute(new Boulder { Name = "Slab" });
        var shown = new BoulderShownHolds(route, null!, null!, panels, null!, null!, logger);

        if (method == "LoadPanelHoldsAsync")
        {
            await new BoulderPanelView(route, shown, null!, panels, null!, logger).LoadPanelHoldsAsync(Guid.NewGuid());
        }
        else
        {
            await shown.RendersOnCurrentPanelsAsync();
        }

        AssertOne(logger.Lines, level, said);
    }

    [Fact]
    public async Task AccountThatCannotBeDeleted()
    {
        var deletion = Substitute.For<IAccountDeletionService>();
        deletion.DeleteAsync(default).ThrowsAsyncForAnyArgs(Broken);
        var reauth = Substitute.For<IAccountReauthService>();
        reauth.VerifyAsync(default, default).ReturnsForAnyArgs(true);
        var page = new DeleteAccount();
        Set(page, "AccountDeletion", deletion);
        Set(page, "Reauth", reauth);
        Set(page, "user", person);
        Set(page, "confirmInput", person.Email!);
        Set(page, "preview", new AccountDeletionPreview());
        Set(page, "requirements", new AccountReauthRequirements { RequiresPassword = true });

        AssertOne(await RunAsync(page, "DeleteAsync"), LogLevel.Error, "delete the account");
    }

    private static void AssertOne(IReadOnlyList<(LogLevel Level, string Message)> lines, LogLevel level, string said)
    {
        var line = Assert.Single(lines);
        Assert.Equal(level, line.Level);
        Assert.Contains(said, line.Message, StringComparison.Ordinal);
    }

    private static void Set(object page, string name, object value)
    {
        page.GetType().GetProperty(name, Any)?.SetValue(page, value);
        page.GetType().GetField(name, Any)?.SetValue(page, value);
    }

    // Runs one method of a page that is not on screen, so drawing it again afterwards fails: only the log counts here.
    private async Task<IReadOnlyList<(LogLevel Level, string Message)>> RunAsync<TPage>(TPage page, string method, params object[] with)
        where TPage : class
    {
        var logger = new CapturingLogger<TPage>();
        Set(page, "Logger", logger);
        Set(page, "CurrentUserService", users);
        Set(page, "Push", push);
        Set(page, "JS", js);
        Set(page, "WallPanelService", panels);

        await Record.ExceptionAsync(() => (Task)typeof(TPage).GetMethod(method, Any)!.Invoke(page, with)!);
        return logger.Lines;
    }

    private async Task SetSessionAsync(SessionPage page)
    {
        var live = new ClimbingSession { Id = Guid.NewGuid(), WallId = Guid.NewGuid() };
        sessions.GetActiveSessionAsync().Returns(_ => live, _ => throw Broken);
        sessions.KeepSessionAsync(default, default).ThrowsAsyncForAnyArgs(Broken);
        sessions.FinishSessionAsync(default, default).ThrowsAsyncForAnyArgs(Broken);
        attempts.GetMyAttemptsAsync(default).ThrowsAsyncForAnyArgs(Broken);
        var state = new SessionState(sessions);
        await state.RefreshAsync();
        Set(page, "SessionState", state);
        Set(page, "Attempts", attempts);
    }
}
