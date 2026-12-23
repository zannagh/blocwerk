// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.SecondFactor;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Shared.ProfilePanes;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>The two-factor card with the real services behind it: what it shows, and what it asks before it sends anything.</summary>
public sealed class TwoFactorCardTests : IDisposable
{
    private readonly WallTestHarness h = new();

    /// <summary>The page loads the person again after the change; the codes must not go with it before anybody read them.</summary>
    [Fact]
    public async Task NewCodes_AreShown_AlsoAfterThePageLoadedThePersonAgain_UntilTheyAreSaved()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        await account.AddCodesAsync(keep: 2);
        await using var card = await CardAsync(account);
        Assert.Contains("2 of 10 recovery codes left.", card.Html(), StringComparison.Ordinal);

        await card.FillAsync("NewCodes", TwoFactorAccount.Password, account.Code());
        await card.PressAsync("MakeCodesAsync");

        Assert.Equal(1, card.Reloads);
        var shown = card.Codes();
        Assert.Equal(10, shown.Count);
        Assert.All(shown, code => Assert.Contains(code, card.Html(), StringComparison.Ordinal));
        Assert.Equal(TotpCheckOutcome.Passed, await account.SignInAsync(shown[0]));
    }

    /// <summary>A reload (after a deploy, for one) takes the codes off the screen before they were saved.</summary>
    [Fact]
    public async Task AfterAReload_TheCardSaysThatTheCodesCannotBeShownAgain_AndOffersNewOnes()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        await using var before = await CardAsync(account);
        await before.FillAsync("NewCodes", TwoFactorAccount.Password, account.Code());
        await before.PressAsync("MakeCodesAsync");
        var made = before.Codes();
        Assert.DoesNotContain("show them again", before.Html(), StringComparison.Ordinal);

        await using var after = await CardAsync(account);

        var html = after.Html();
        Assert.All(made, code => Assert.DoesNotContain(code, html, StringComparison.Ordinal));
        Assert.Contains("id=\"two-factor\" open", html, StringComparison.Ordinal);
        Assert.Contains("10 of 10 recovery codes left. We can&#x27;t show them again. Not saved? Make new ones.", html, StringComparison.Ordinal);
        Assert.Contains(">Make new codes</button>", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("NewCodes", "MakeCodesAsync")]
    [InlineData("LostPhone", "DisableAsync")]
    public async Task ARefusedTry_LeavesNoPasswordInTheField(string panel, string press)
    {
        var account = await TwoFactorAccount.AddAsync(h);
        await account.AddCodesAsync();
        await using var card = await CardAsync(account);

        await card.FillAsync(panel, TwoFactorAccount.Password, "ABCD-EFGH-JKMN-PQRS");
        await card.PressAsync(press);

        Assert.True((await account.ReloadAsync()).TotpEnabled);
        Assert.Equal(string.Empty, card.Password());
    }

    [Fact]
    public async Task ARecoveryCodeWithoutAPassword_IsAskedForIt_AndIsNoWrongTry()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var codes = await account.AddCodesAsync();
        await using var card = await CardAsync(account);

        for (var i = 0; i < 6; i++)
        {
            await card.FillAsync("LostPhone", string.Empty, codes[0]);
            await card.PressAsync("DisableAsync");
            Assert.Contains("Enter your password too.", card.Html(), StringComparison.Ordinal);
        }

        await card.FillAsync("LostPhone", TwoFactorAccount.Password, codes[0]);
        await card.PressAsync("DisableAsync");

        Assert.False((await account.ReloadAsync()).TotpEnabled);
        Assert.Contains("Two-factor was switched off.", card.Html(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, "Enter your password too.")]
    [InlineData(true, "Enter the code from your authenticator too.")]
    public async Task NewCodesWithAnEmptyField_AskForIt_AndCostNoTry(bool withPassword, string sentence)
    {
        var account = await TwoFactorAccount.AddAsync(h);
        await using var card = await CardAsync(account);

        for (var i = 0; i < 6; i++)
        {
            await card.FillAsync("NewCodes", withPassword ? TwoFactorAccount.Password : string.Empty, withPassword ? " " : "123456");
            await card.PressAsync("MakeCodesAsync");
            Assert.Contains(sentence, card.Html(), StringComparison.Ordinal);
        }

        await card.FillAsync("NewCodes", TwoFactorAccount.Password, account.Code());
        await card.PressAsync("MakeCodesAsync");

        Assert.Equal(10, card.Codes().Count);
    }

    [Theory]
    [InlineData("NewCodes", "MakeCodesAsync", "ABCD-EFGH-JKMN-PQRS")]
    [InlineData("LostPhone", "DisableAsync", "ABCD-EFGH-JKMN-PQRS")]
    [InlineData("None", "DisableAsync", "000000")]
    public async Task AWrongTry_NamesTheWait(string panel, string press, string code)
    {
        var account = await TwoFactorAccount.AddAsync(h);
        await using var card = await CardAsync(account);

        await card.FillAsync(panel, "wrong", code);
        await card.PressAsync(press);

        Assert.Contains(WrongTryLimit.Sentence, card.Html(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, "You have no recovery codes yet. Make ten, so", true)]
    [InlineData(10, "10 of 10 recovery codes left.", false)]
    public async Task TheCard_SaysHowManyAreLeft_AndOpensItselfWhenTheyAreFew(int left, string sentence, bool open)
    {
        var account = await TwoFactorAccount.AddAsync(h);
        await account.AddCodesAsync(left);

        await using var card = await CardAsync(account);

        Assert.Contains(sentence, card.Html(), StringComparison.Ordinal);
        Assert.Equal(open, card.Html().Contains("id=\"two-factor\" open", StringComparison.Ordinal));
    }

    /// <summary>What is typed or pressed before the page is live reaches nobody, so it is off until then.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task EveryButtonAndField_IsOff_UntilThePageIsLive(bool twoFactorOn, bool live)
    {
        var account = await TwoFactorAccount.AddAsync(h);
        if (!twoFactorOn)
        {
            await account.ChangeAsync(u => (u.TotpEnabled, u.TotpSecretProtected) = (false, null));
        }

        await using var card = await CardAsync(account, live);

        var html = card.Html();
        var group = html.IndexOf("<fieldset", StringComparison.Ordinal);
        var first = new[] { "<button", "<input" }.Min(tag => html.IndexOf(tag, StringComparison.Ordinal));
        Assert.InRange(group, 0, first);
        Assert.True(html.LastIndexOf("<button", StringComparison.Ordinal) < html.IndexOf("</fieldset>", StringComparison.Ordinal));
        Assert.Equal(!live, html[group..html.IndexOf('>', group)].Contains(" disabled", StringComparison.Ordinal));
        Assert.True(html.IndexOf("<summary>", StringComparison.Ordinal) < group);
    }

    public void Dispose() => h.Dispose();

    private async Task<Card> CardAsync(TwoFactorAccount account, bool live = true)
    {
        var card = new Card(account, live);
        await card.StartAsync();
        return card;
    }

    private sealed class Card : IAsyncDisposable, IComponentActivator
    {
        private readonly TwoFactorAccount account;
        private readonly ServiceProvider services;
        private readonly InteractiveHtmlRenderer renderer;
        private Func<string> html = () => string.Empty;
        private ProfileTwoFactorCard? made;

        public Card(TwoFactorAccount account, bool live)
        {
            this.account = account;
            services = new ServiceCollection().AddLogging().AddSingleton<ICurrentUserService>(account.Page()).AddSingleton(account.RecoveryCodes)
                .AddSingleton<NavigationManager>(new Here()).AddSingleton(Substitute.For<IJSRuntime>())
                .AddSingleton<IComponentActivator>(this).BuildServiceProvider();
            renderer = new InteractiveHtmlRenderer(services, live);
        }

        public int Reloads { get; private set; }

        public async Task StartAsync() => html = await renderer.RenderLiveAsync<ProfileTwoFactorCard>(new()
        {
            [nameof(ProfileTwoFactorCard.Target)] = await account.ReloadAsync(),
            [nameof(ProfileTwoFactorCard.OnSelfChanged)] = EventCallback.Factory.Create(this, ReloadAsync),
        });

        public string Html() => html();

        public string Password() => (string)Field("password").GetValue(made)!;

        public IReadOnlyList<string> Codes() => (IReadOnlyList<string>)Field("codes").GetValue(made)!;

        public Task FillAsync(string panel, string password, string code) => renderer.Dispatcher.InvokeAsync(() =>
        {
            Method("Show").Invoke(made, [Enum.Parse(Field("panel").FieldType, panel)]);
            Field("password").SetValue(made, password);
            Field("code").SetValue(made, code);
        });

        // Through the component's own event handling, so it draws itself afterwards as after a click.
        public Task PressAsync(string handler) => renderer.Dispatcher.InvokeAsync(() =>
            EventCallback.Factory.Create(made!, () => (Task)Method(handler).Invoke(made, null)!).InvokeAsync());

        public IComponent CreateInstance(Type componentType)
        {
            var component = (IComponent)Activator.CreateInstance(componentType)!;
            made = component as ProfileTwoFactorCard ?? made;
            return component;
        }

        public async ValueTask DisposeAsync()
        {
            await renderer.DisposeAsync();
            await services.DisposeAsync();
        }

        private static FieldInfo Field(string name) =>
            typeof(ProfileTwoFactorCard).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;

        private static MethodInfo Method(string name) =>
            typeof(ProfileTwoFactorCard).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!;

        // What the profile page does: the same card gets the person as they are now.
        private async Task ReloadAsync()
        {
            Reloads++;
            typeof(ProfileTwoFactorCard).GetProperty(nameof(ProfileTwoFactorCard.Target))!.SetValue(made, await account.ReloadAsync());
        }

        private sealed class Here : NavigationManager
        {
            public Here() => Initialize("https://bw.test/", "https://bw.test/profile?tab=account");
        }
    }
}
