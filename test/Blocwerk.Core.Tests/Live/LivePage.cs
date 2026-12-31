// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Reflection;
using Blocwerk.Core.Tests.Public;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.Live;

/// <summary>One component kept open in a circuit, read as HTML while others write.</summary>
internal sealed class LivePage<T> : IComponentActivator, IAsyncDisposable
    where T : IComponent
{
    private InteractiveHtmlRenderer renderer = null!;
    private Func<string> html = () => string.Empty;

    public T Component { get; private set; } = default!;

    public string Html => WebUtility.HtmlDecode(html());

    public static async Task<LivePage<T>> OpenAsync(Action<IServiceCollection> services, Dictionary<string, object?> parameters)
    {
        var page = new LivePage<T>();
        var collection = new ServiceCollection();
        collection.AddLogging().AddSingleton<IComponentActivator>(page);
        services(collection);
        page.renderer = new InteractiveHtmlRenderer(new GuestPageServices(collection.BuildServiceProvider()));
        page.html = await page.renderer.RenderLiveAsync<T>(parameters);
        return page;
    }

    public IComponent CreateInstance(Type componentType)
    {
        var component = (IComponent)Activator.CreateInstance(componentType)!;
        if (component is T shown)
        {
            Component = shown;
        }

        return component;
    }

    /// <summary>What somebody has typed and not sent.</summary>
    public void Type(string field, string text) =>
        typeof(T).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(Component, text);

    public Task ShowsAsync(string text) => CircuitCacheFixture.WaitUntilAsync(() => Html.Contains(text, StringComparison.Ordinal));

    public Task NoLongerShowsAsync(string text) => CircuitCacheFixture.WaitUntilAsync(() => !Html.Contains(text, StringComparison.Ordinal));

    public async ValueTask DisposeAsync() => await renderer.DisposeAsync();
}
