// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Runtime.CompilerServices;
using Blocwerk.Authentication.Apple;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Tests.AccountChanges;
using Blocwerk.Web.Components.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests.DevicePasswordSignIn;

/// <summary>Where the pages after a sign-in lead on to.</summary>
public sealed class ContinueLinkTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public static TheoryData<string?, string> Addresses() => new()
    {
        { "/walls/mine?tab=2", "/walls/mine?tab=2" },
        { null, "/walls" },
        { string.Empty, "/walls" },
        { "walls", "/walls" },
        { "//other.example", "/walls" },
        { "/\\other.example", "/walls" },
        { "https://other.example/", "/walls" },
        { "/\t/other.example", "/walls" },
        { "/\n/other.example", "/walls" },
        { "/\r/other.example", "/walls" },
        { "/\t\\other.example", "/walls" },
    };

    [Theory]
    [MemberData(nameof(Addresses))]
    public void OnlyALocalAddress_ComesBack(string? asked, string expected) =>
        Assert.Equal(expected, LocalReturnUrl.Or(asked, "/walls"));

    [Theory]
    [MemberData(nameof(Addresses))]
    public async Task TheNoticePage_LeadsOnlyToALocalAddress(string? asked, string expected)
    {
        var account = await TwoFactorAccount.AddAsync(h);

        var (html, wentTo) = await RenderAsync(new SignInNotice { ReturnUrl = asked }, account.RecoveryCodes);

        Assert.Null(wentTo);
        Assert.Contains("You are signed in", html, StringComparison.Ordinal);
        Assert.Contains($"href=\"{expected}\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("other.example", html, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Addresses))]
    public async Task TheApplePage_LeadsOnlyToALocalAddress(string? asked, string expected)
    {
        var account = await TwoFactorAccount.AddAsync(h);

        var (html, _) = await RenderAsync(new AppleConfirm { ReturnUrl = asked }, account.RecoveryCodes);

        Assert.Contains($"href=\"{expected}\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("other.example", html, StringComparison.Ordinal);
    }

    /// <summary>The person has signed in by then, so a fault goes on to where they wanted to go.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ANoticeThatCannotBeRead_GoesOn_AndSaysNothingOfASession(bool fault)
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var nobody = Substitute.For<ICurrentUserService>();
        nobody.GetCurrentUserAsync().Returns<Core.Entities.User>(_ => throw new UnauthorizedAccessException());
        var broken = Substitute.For<IDbContextFactory<BlocwerkDbContext>>();
        broken.CreateDbContextAsync(Arg.Any<CancellationToken>()).Returns<BlocwerkDbContext>(_ => throw new InvalidOperationException("no database"));
        var codes = new RecoveryCodeService(fault ? account.Page() : nobody, null!, fault ? broken : h.DbContextFactory, null!);

        var (html, wentTo) = await RenderAsync(new SignInNotice { ReturnUrl = "/walls/mine" }, codes);

        Assert.Equal("/walls/mine", wentTo);
        Assert.DoesNotContain("You are signed in", html, StringComparison.Ordinal);
    }

    /// <summary>Switching off ends these steps, so the key comes before it; signing out before it would cost a second code.</summary>
    [Fact]
    public async Task ALostPhone_WithTwoFactorOn_RemovesItsKeyThenSwitchesOff()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var codes = await account.AddCodesAsync();
        Assert.Equal(TotpCheckOutcome.Passed, await account.SignInAsync(codes[0]));

        var (html, _) = await RenderAsync(new SignInNotice(), account.RecoveryCodes);

        var steps = new[] { "Remove its key", "Switch two-factor off", "Sign out everywhere</a>", "Set two-factor up" }
            .Select(step => html.IndexOf(step, StringComparison.Ordinal)).ToList();
        Assert.DoesNotContain(-1, steps);
        Assert.Equal(steps.Order(), steps);
    }

    public void Dispose() => h.Dispose();

    private static async Task<(string Html, string? WentTo)> RenderAsync<T>(T page, RecoveryCodeService codes)
        where T : class, IComponent
    {
        var navigation = new Navigation();
        await using var services = new ServiceCollection().AddSingleton(codes)
            .AddSingleton(Substitute.For<IKioskContext>()).AddSingleton(Substitute.For<ICurrentUserService>())
            .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor()).AddSingleton(Substitute.For<IJSRuntime>())
            .AddSingleton((AppleWebSignIn)RuntimeHelpers.GetUninitializedObject(typeof(AppleWebSignIn))) // not reached without a request
            .AddSingleton<NavigationManager>(navigation).AddSingleton<IComponentActivator>(new Ready(page)).BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var html = await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<T>()).ToHtmlString());
        return (html, navigation.WentTo);
    }

    // The page with its query already read: nothing supplies one here.
    private sealed class Ready(IComponent page) : IComponentActivator
    {
        public IComponent CreateInstance(Type componentType) =>
            componentType == page.GetType() ? page : (IComponent)Activator.CreateInstance(componentType)!;
    }

    private sealed class Navigation : NavigationManager
    {
        public Navigation() => Initialize("https://bw.test/", "https://bw.test/account/sign-in-notice");

        public string? WentTo { get; private set; }

        protected override void NavigateToCore(string uri, NavigationOptions options) => WentTo = uri;
    }
}
