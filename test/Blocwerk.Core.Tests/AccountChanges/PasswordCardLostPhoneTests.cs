// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Shared.ProfilePanes;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>What the password card tells somebody without phone and password: "Forgot password?" needs a confirmed address.</summary>
public sealed class PasswordCardLostPhoneTests : IDisposable
{
    private const string OutAndReset = "Sign out, choose \"Forgot password?\"";
    private const string WriteFirst = "Write to us before you sign out.";

    private readonly WallTestHarness h = new();

    [Theory]
    [InlineData(true, OutAndReset, WriteFirst)]
    [InlineData(false, WriteFirst, OutAndReset)]
    public async Task OnlyAConfirmedAddress_IsToldToSignOut(bool confirmed, string told, string notTold)
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var user = await account.ReloadAsync();
        user.EmailVerified = confirmed;

        var html = WebUtility.HtmlDecode(await RenderAsync(account, user));

        Assert.Contains(told, html, StringComparison.Ordinal);
        Assert.DoesNotContain(notTold, html, StringComparison.Ordinal);
    }

    public void Dispose() => h.Dispose();

    private static async Task<string> RenderAsync(TwoFactorAccount account, User user)
    {
        await using var services = new ServiceCollection().AddLogging()
            .AddSingleton(new SessionRenewal(Substitute.For<IAccountSessionStates>(), TimeProvider.System))
            .AddSingleton(Substitute.For<AuthenticationStateProvider>())
            .AddSingleton(new BlocwerkSettings())
            .AddSingleton(new OwnSignOut(TimeProvider.System))
            .AddSingleton<NavigationManager>(new ProfilePage())
            .AddSingleton(account.OwnPassword)
            .BuildServiceProvider();
        await using var renderer = new InteractiveHtmlRenderer(services);
        return await renderer.RenderAsync<ProfilePasswordCard>(new() { [nameof(ProfilePasswordCard.Target)] = user });
    }

    private sealed class ProfilePage : NavigationManager
    {
        public ProfilePage() => Initialize("https://bw.test/", "https://bw.test/profile?tab=account");
    }
}
