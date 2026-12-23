// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Shared.ProfilePanes;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>
/// The e-mail card reads what it has to ask for after it is live. Until then "Send code" is off, and what was entered early
/// is not taken over yet: the field for the password is not there.
/// </summary>
public sealed class EmailCardEarlyEntryTests : IDisposable
{
    private readonly WallTestHarness h = new();

    [Fact]
    public async Task UntilTheCardKnowsWhatToAsk_SendIsOff_AndEarlyEntriesWait()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var person = await account.ReloadAsync();
        var asking = new TaskCompletionSource<User>();
        var people = Substitute.For<ICurrentUserService>();
        people.GetCurrentUserAsync().Returns(asking.Task);
        var service = new RecoveryEmailService(
            people,
            account.Reauth,
            Substitute.For<IEmailVerificationService>(),
            account.Mail,
            h.DbContextFactory,
            NullLogger<RecoveryEmailService>.Instance);
        var settings = new BlocwerkSettings();
        (settings.Smtp.Host, settings.Smtp.From) = ("mail.example.test", "bw@example.test");
        await using var services = new ServiceCollection().AddLogging().AddSingleton(settings).AddSingleton(service).BuildServiceProvider();
        await using var renderer = new InteractiveHtmlRenderer(services);

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var root = renderer.BeginRenderingComponent(
                typeof(ProfileEmailCard),
                ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(ProfileEmailCard.Target)] = person }));
            Assert.Equal((true, false), State(root.ToHtmlString()));

            asking.SetResult(person);
            await root.QuiescenceTask;
            Assert.Equal((false, true), State(root.ToHtmlString()));
            Assert.Contains("id=\"email-password\"", root.ToHtmlString(), StringComparison.Ordinal);
        });
    }

    public void Dispose() => h.Dispose();

    private static (bool SendIsOff, bool TakesEntries) State(string html)
    {
        var group = html.IndexOf("<fieldset", StringComparison.Ordinal);
        return (html[group..html.IndexOf('>', group)].Contains(" disabled", StringComparison.Ordinal),
            html.Contains("data-bw-carry-ready", StringComparison.Ordinal));
    }
}
