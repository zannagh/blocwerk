// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.AppleWeb;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Pages.Settings;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>The delete page asks for the proof last, because the proof uses the authenticator's code up.</summary>
public sealed class DeleteAccountProofTests
{
    private readonly User user = new() { Identifier = "local__anna", DisplayName = "Anna" };
    private readonly IAccountDeletionService deletion = Substitute.For<IAccountDeletionService>();
    private readonly IAccountReauthService reauth = Substitute.For<IAccountReauthService>();

    public DeleteAccountProofTests() =>
        reauth.GetRequirementsAsync().Returns(new AccountReauthRequirements { RequiresPassword = true, RequiresTotp = true });

    /// <summary>The co-admin left the wall while the page was open.</summary>
    [Fact]
    public async Task AWallThatNeedsAnOwnerByNow_IsSaidBeforeTheCodeIsUsed()
    {
        deletion.PreviewAsync(user.Id, Arg.Any<CancellationToken>())
            .Returns(new AccountDeletionPreview(), new AccountDeletionPreview { BlockingWallNames = ["The Attic"] });

        Assert.Equal("A wall still needs an owner: The Attic. Hand it over first.", await DeleteAsync());

        await reauth.DidNotReceiveWithAnyArgs().VerifyAsync(default, default);
        await deletion.DidNotReceiveWithAnyArgs().DeleteAsync(default, default);
    }

    [Fact]
    public async Task AUsedCode_IsSaid_AndNothingIsDeleted()
    {
        deletion.PreviewAsync(user.Id, Arg.Any<CancellationToken>()).Returns(new AccountDeletionPreview());
        reauth.VerifyAsync(Arg.Any<string?>(), Arg.Any<string?>()).ThrowsAsync(new UsedAuthenticatorCodeException());

        Assert.Equal(UsedAuthenticatorCodeException.Sentence, await DeleteAsync());

        await deletion.DidNotReceiveWithAnyArgs().DeleteAsync(default, default);
    }

    [Theory]
    [InlineData("", "123456", "Enter your password too.")]
    [InlineData("a-password", " ", "Enter the code from your authenticator too.")]
    public async Task AnEmptyField_IsAskedFor_AndCostsNoTry(string password, string code, string sentence)
    {
        deletion.PreviewAsync(user.Id, Arg.Any<CancellationToken>()).Returns(new AccountDeletionPreview());

        Assert.Equal(sentence, await DeleteAsync(password, code));

        await reauth.DidNotReceiveWithAnyArgs().VerifyAsync(default, default);
    }

    [Fact]
    public async Task AWrongTry_NamesTheWait()
    {
        deletion.PreviewAsync(user.Id, Arg.Any<CancellationToken>()).Returns(new AccountDeletionPreview());
        reauth.VerifyAsync(Arg.Any<string?>(), Arg.Any<string?>()).Returns(false);

        Assert.Equal(
            $"That didn't match. Check your password and authenticator code and try again. {WrongTryLimit.Sentence}", await DeleteAsync());
    }

    private static MemberInfo Member(string name) =>
        typeof(DeleteAccount).GetMember(name, BindingFlags.Instance | BindingFlags.NonPublic).Single();

    // The page as it is rendered, the name typed in and the button pressed; what it says then.
    private async Task<string?> DeleteAsync(string password = "a-password", string code = "123456")
    {
        var people = Substitute.For<ICurrentUserService>();
        people.GetCurrentUserAsync().Returns(user);
        var pages = new Pages();
        using var apple = new AppleWebHarness();
        await using var services = new ServiceCollection().AddLogging().AddSingleton(apple.Kept).AddSingleton(people).AddSingleton(deletion).AddSingleton(reauth)
            .AddSingleton(Substitute.For<AuthenticationStateProvider>()).AddSingleton<NavigationManager, SiteNavigation>()
            .AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider()).AddSingleton<LogoutTicket>()
            .AddSingleton<IComponentActivator>(pages).BuildServiceProvider();
        await using var renderer = new InteractiveHtmlRenderer(services);
        await renderer.RenderAsync<DeleteAccount>([]);

        var page = pages.Page!;
        ((FieldInfo)Member("confirmInput")).SetValue(page, user.Name);
        ((FieldInfo)Member("passwordInput")).SetValue(page, password);
        ((FieldInfo)Member("totpInput")).SetValue(page, code);
        await renderer.Dispatcher.InvokeAsync(() => (Task)((MethodInfo)Member("DeleteAsync")).Invoke(page, null)!);
        return (string?)((FieldInfo)Member("error")).GetValue(page);
    }

    private sealed class SiteNavigation : NavigationManager
    {
        public SiteNavigation() => Initialize("https://bw.test/", "https://bw.test/settings/delete-account");
    }

    private sealed class Pages : IComponentActivator
    {
        public DeleteAccount? Page { get; private set; }

        public IComponent CreateInstance(Type componentType)
        {
            var made = (IComponent)Activator.CreateInstance(componentType)!;
            Page = made as DeleteAccount ?? Page;
            return made;
        }
    }
}
