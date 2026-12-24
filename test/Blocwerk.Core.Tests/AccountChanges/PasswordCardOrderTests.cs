// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using System.Security.Claims;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Shared.ProfilePanes;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>
/// The password card itself: it announces its session before the password is stored, since that ends the session, and takes
/// it back if nothing was stored (<see cref="SessionRenewal"/>).
/// </summary>
public sealed class PasswordCardOrderTests : IDisposable
{
    private readonly WallTestHarness h = new();
    private readonly IPasswordLoginService passwords = Substitute.For<IPasswordLoginService>();
    private readonly SiteNavigation navigation = new();
    private readonly SessionRenewal renewal = new(Substitute.For<IAccountSessionStates>(), TimeProvider.System);
    private readonly ClaimsPrincipal session = new(new ClaimsIdentity(
        [new Claim(ClaimTypes.NameIdentifier, "me"), new Claim(BrowserSessionStart.ClaimType, "1")], "test"));

    private bool announcedWhenStored;
    private string? shownError;

    [Fact]
    public async Task TheSession_IsAnnouncedBeforeThePasswordIsStored_AndStaysSo()
    {
        Storing().Returns(_ =>
        {
            announcedWhenStored = IsAnnounced();
            return DateTimeOffset.UtcNow;
        });

        await SaveAsync();

        Assert.True(announcedWhenStored);
        Assert.Contains(SessionRenewal.Path, navigation.Uri, StringComparison.Ordinal);
        Assert.True(IsAnnounced());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IfNothingWasStored_TheAnnouncementIsTakenBack(bool refused)
    {
        Storing().ThrowsAsync(_ =>
        {
            announcedWhenStored = IsAnnounced();
            return refused ? new UserFacingException("That name is taken.") : new InvalidOperationException("relation \"Users\"");
        });

        await SaveAsync();

        Assert.True(announcedWhenStored);
        Assert.DoesNotContain(SessionRenewal.Path, navigation.Uri, StringComparison.Ordinal);
        Assert.False(IsAnnounced());
        Assert.Equal(refused ? "That name is taken." : "Couldn't save your password. Please try again.", shownError);
    }

    [Fact]
    public async Task ASecondClick_DoesNothing_WhileTheFirstOneIsSaving()
    {
        var saving = new TaskCompletionSource<DateTimeOffset>();
        Storing().Returns(_ => saving.Task, _ => throw new UserFacingException("That didn't match."));

        await SaveAsync(async click =>
        {
            var first = click();
            await click();
            Assert.True(IsAnnounced());
            saving.SetResult(DateTimeOffset.UtcNow);
            await first;
        });

        await passwords.ReceivedWithAnyArgs(1).SetPasswordAsync(default, default!, default!, default, default);
        Assert.Contains(SessionRenewal.Path, navigation.Uri, StringComparison.Ordinal);
        Assert.True(IsAnnounced());
    }

    public void Dispose() => h.Dispose();

    private Task<DateTimeOffset> Storing() => passwords.SetPasswordAsync(
        Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<bool>());

    private bool IsAnnounced() => renewal.Awaits(new DefaultHttpContext(), session);

    // The form is filled in and its button pressed, on the card as the page renders it.
    private Task SaveAsync() => SaveAsync(click => click());

    private async Task SaveAsync(Func<Func<Task>, Task> press)
    {
        var user = new User { Identifier = $"me__{Guid.NewGuid():N}" };
        await using (var db = h.CreateContext())
        {
            db.Users.Add(user);
            await db.SaveChangesAsync();
        }

        h.ActingUser = user;
        var signedIn = Substitute.For<AuthenticationStateProvider>();
        signedIn.GetAuthenticationStateAsync().Returns(new AuthenticationState(session));
        var cards = new Cards();
        await using var services = new ServiceCollection().AddLogging().AddSingleton(renewal).AddSingleton(signedIn).AddSingleton(new BlocwerkSettings())
            .AddSingleton(new OwnSignOut(TimeProvider.System)).AddSingleton<NavigationManager>(navigation).AddSingleton<IComponentActivator>(cards)
            .AddSingleton(new OwnPasswordService(
                h.CurrentUser, Substitute.For<IAccountReauthService>(), Substitute.For<IEmailVerificationService>(), passwords, h.DbContextFactory))
            .BuildServiceProvider();
        await using var renderer = new InteractiveHtmlRenderer(services);
        await renderer.RenderAsync<ProfilePasswordCard>(new() { [nameof(ProfilePasswordCard.Target)] = user });

        Fill(cards.Card!, "username", "me");
        Fill(cards.Card!, "password", "correct-horse-1");
        Fill(cards.Card!, "confirm", "correct-horse-1");
        await renderer.Dispatcher.InvokeAsync(() => press(() => (Task)Member(cards.Card!, "SaveAsync").Invoke(cards.Card, null)!));
        shownError = (string?)typeof(ProfilePasswordCard).GetField("error", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(cards.Card);
    }

    private static void Fill(ProfilePasswordCard card, string field, string value) =>
        typeof(ProfilePasswordCard).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(card, value);

    private static MethodInfo Member(ProfilePasswordCard card, string name) =>
        card.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!;

    private sealed class SiteNavigation : NavigationManager
    {
        public SiteNavigation() => Initialize("https://bw.test/", "https://bw.test/profile");

        protected override void NavigateToCore(string uri, bool forceLoad) => Uri = ToAbsoluteUri(uri).ToString();
    }

    private sealed class Cards : IComponentActivator
    {
        public ProfilePasswordCard? Card { get; private set; }

        public IComponent CreateInstance(Type componentType)
        {
            var made = (IComponent)Activator.CreateInstance(componentType)!;
            Card = made as ProfilePasswordCard ?? Card;
            return made;
        }
    }
}
