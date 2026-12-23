// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>What the editor's pages ask for. A service of ours that a test did not name is a substitute that knows nothing.</summary>
internal sealed class PageServices : IServiceProvider, IAsyncDisposable
{
    private readonly Dictionary<Type, object> substitutes = [];
    private readonly ServiceProvider named;

    private PageServices(ServiceProvider named) => this.named = named;

    /// <summary>The services, with <paramref name="browser"/> and whatever <paramref name="more"/> adds.</summary>
    public static async Task<PageServices> CreateAsync(PageBrowser browser, Action<IServiceCollection>? more = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IJSRuntime>(browser);
        services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor());
        services.AddSingleton<IDbContextFactory<Blocwerk.Core.Data.BlocwerkDbContext>>(new TestDbContextFactory(TestDbContextFactory.IsolatedDatabase()));
        services.AddSingleton<KeyboardShortcutGate>();
        services.AddSingleton<NavigationManager>(new PageAddress());
        more?.Invoke(services);
        var provider = services.BuildServiceProvider();

        // Answered before the page opens, so the page registers its keys in its own turn and not some moment later.
        await provider.GetRequiredService<KeyboardShortcutGate>().IsAllowedAsync(browser);
        return new PageServices(provider);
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
