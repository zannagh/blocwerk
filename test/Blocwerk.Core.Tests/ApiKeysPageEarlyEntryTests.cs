// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using System.Text.RegularExpressions;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Public;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using KeysPage = Blocwerk.Web.Components.Pages.Settings.ApiKeys;

namespace Blocwerk.Core.Tests;

/// <summary>What was entered on the API keys page before it was live is handed over once the keys are read. No key is made before that.</summary>
public sealed class ApiKeysPageEarlyEntryTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public async Task WhileTheKeysAreRead_NoKeyIsMade_ThenOneWithoutTheRightTakenAway()
    {
        var reading = new TaskCompletionSource<IReadOnlyList<ApiKey>>();
        var keys = Substitute.For<IApiKeyService>();
        keys.GetUserKeysAsync(default, default).ReturnsForAnyArgs(reading.Task);
        keys.CreateUserKeyAsync(default, default, string.Empty, default).ReturnsForAnyArgs((new ApiKey { Name = "Sensor", KeyHash = "hash", Prefix = "bw" }, "token"));
        var people = Substitute.For<ICurrentUserService>();
        people.GetCurrentUserAsync().Returns(new User { Id = Guid.NewGuid(), Identifier = "admin", Role = IdentityRole.Admin });
        var made = new Keeper();
        var given = new ServiceCollection().AddSingleton(keys).AddSingleton(people).AddSingleton<IComponentActivator>(made).BuildServiceProvider();
        await using var renderer = new InteractiveHtmlRenderer(new GuestPageServices(given));

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var root = renderer.BeginRenderingComponent(typeof(KeysPage), ParameterView.Empty);
            Enter(made.Page!, "name", "Sensor");
            Assert.True(IsOff(root.ToHtmlString()));
            await CreateAsync(made.Page!);
            await keys.DidNotReceiveWithAnyArgs().CreateUserKeyAsync(default, default, string.Empty, default);

            reading.SetResult([]);
            await root.QuiescenceTask;
            Enter(made.Page!, "allowWrite", false);
            Assert.False(IsOff(root.ToHtmlString()));
            await CreateAsync(made.Page!);
        });

        await keys.ReceivedWithAnyArgs(1).CreateUserKeyAsync(default, default, string.Empty, default);
        await keys.Received(1).CreateUserKeyAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), "Sensor", null, false, false, Arg.Any<CancellationToken>());
    }

    private static bool IsOff(string html) => Regex.IsMatch(html, "<button[^>]*btn-submit[^>]* disabled");

    private static void Enter(KeysPage page, string field, object value)
    {
        typeof(KeysPage).GetField(field, Hidden)!.SetValue(page, value);
        typeof(ComponentBase).GetMethod("StateHasChanged", Hidden)!.Invoke(page, null);
    }

    private static Task CreateAsync(KeysPage page) => (Task)typeof(KeysPage).GetMethod("Create", Hidden)!.Invoke(page, null)!;

    /// <summary>Makes the components and keeps the page.</summary>
    private sealed class Keeper : IComponentActivator
    {
        public KeysPage? Page { get; private set; }

        public IComponent CreateInstance(Type componentType)
        {
            var component = (IComponent)Activator.CreateInstance(componentType)!;
            Page = component as KeysPage ?? Page;
            return component;
        }
    }
}
