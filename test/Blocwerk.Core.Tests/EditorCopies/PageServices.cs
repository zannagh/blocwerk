// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using NSubstitute;
using NSubstitute.Core;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>What the editor's pages ask for. A service of ours that a test did not name is a substitute that knows nothing.</summary>
internal sealed class PageServices : IServiceProvider, IAsyncDisposable
{
    // How a method that only reads begins: a whole word, so "Can" does not hide a Cancel. The last three are properties and events.
    private static readonly Regex Question = new("^((Get|Is|Can|Has|List|Peek|Find)(?![a-z])|get_|add_|remove_)");

    private readonly Dictionary<Type, object> substitutes = [];
    private readonly Dictionary<object, int> callsTaken = new(ReferenceEqualityComparer.Instance);
    private readonly ServiceProvider named;
    private readonly List<(string Name, object Service)> givenSubstitutes;

    private PageServices(ServiceProvider named, List<(string Name, object Service)> givenSubstitutes) =>
        (this.named, this.givenSubstitutes) = (named, givenSubstitutes);

    /// <summary>The services, with <paramref name="browser"/> and whatever <paramref name="more"/> adds.</summary>
    public static async Task<PageServices> CreateAsync(PageBrowser browser, Action<IServiceCollection>? more = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IJSRuntime>(browser);
        services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor());
        services.AddSingleton<IDbContextFactory<Blocwerk.Core.Data.BlocwerkDbContext>>(new TestDbContextFactory(TestDbContextFactory.IsolatedDatabase()));
        services.AddSingleton<KeyboardShortcutGate>();
        services.AddSingleton(new Blocwerk.Core.Configuration.BlocwerkSettings());
        services.AddSingleton<NavigationManager>(new PageAddress());
        more?.Invoke(services);
        var provider = services.BuildServiceProvider();

        // Answered before the page opens, so the page registers its keys in its own turn and not some moment later.
        await provider.GetRequiredService<KeyboardShortcutGate>().IsAllowedAsync(browser);
        return new PageServices(provider, [.. services
            .Where(s => s.ImplementationInstance is ICallRouterProvider)
            .Select(s => (s.ServiceType.Name, s.ImplementationInstance!))]);
    }

    /// <summary>What the page asked our services to do since the last time this was asked. Questions are left out: their answers are on the page.</summary>
    public List<string> TakeCalls()
    {
        var taken = new List<string>();
        foreach (var (name, service) in givenSubstitutes.Concat(substitutes.Select(s => (s.Key.Name, s.Value))).OrderBy(s => s.Item1, StringComparer.Ordinal))
        {
            var received = service.ReceivedCalls().ToList();
            taken.AddRange(received.Skip(callsTaken.GetValueOrDefault(service))
                .Where(c => !Question.IsMatch(c.GetMethodInfo().Name))
                .Select(c => PlainText.Call($"{name}.{c.GetMethodInfo().Name}", c.GetArguments())));
            callsTaken[service] = received.Count;
        }

        return taken;
    }

    /// <inheritdoc />
    public object? GetService(Type serviceType)
    {
        if (named.GetService(serviceType) is { } service)
        {
            return service;
        }

        if (!serviceType.IsInterface || serviceType.Namespace?.StartsWith("Blocwerk.", StringComparison.Ordinal) != true)
        {
            return null;
        }

        return substitutes.TryGetValue(serviceType, out var known) ? known : substitutes[serviceType] = Substitute.For([serviceType], []);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => named.DisposeAsync();

    /// <summary>A page address that never changes.</summary>
    private sealed class PageAddress : NavigationManager
    {
        public PageAddress() => Initialize("http://localhost/", "http://localhost/walls");

        protected override void NavigateToCore(string uri, NavigationOptions options)
        {
        }

        protected override void SetNavigationLockState(bool value)
        {
        }
    }
}
