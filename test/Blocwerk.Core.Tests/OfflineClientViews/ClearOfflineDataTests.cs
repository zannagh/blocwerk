// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Client.Layout;
using Blocwerk.Client.Store;
using Blocwerk.Core.Tests.OfflineClientStore;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.OfflineClientViews;

/// <summary>"Clear offline data": a clear that failed says so, until one works.</summary>
public sealed class ClearOfflineDataTests
{
    private const string Failed = "role=\"alert\"";

    [Fact]
    public async Task AFailedClear_SaysSo_UntilOneWorks()
    {
        var source = new FakeStoreSource { ClearFails = true };
        var made = new Made();
        await using var services = new ServiceCollection().AddLogging().AddSingleton(new ClientStore(source))
            .AddSingleton<IComponentActivator>(made).BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var button = await renderer.Dispatcher.InvokeAsync(() => renderer.RenderComponentAsync<ClearOfflineData>());
        Task<string> PressAsync() => renderer.Dispatcher.InvokeAsync(async () =>
        {
            await made.PressAsync();
            return button.ToHtmlString();
        });

        Assert.DoesNotContain(Failed, await renderer.Dispatcher.InvokeAsync(button.ToHtmlString), StringComparison.Ordinal);
        var afterFailing = await PressAsync();
        source.ClearFails = false;
        var afterWorking = await PressAsync();

        Assert.Contains(Failed, afterFailing, StringComparison.Ordinal);
        Assert.DoesNotContain(" disabled", afterFailing, StringComparison.Ordinal);
        Assert.DoesNotContain(Failed, afterWorking, StringComparison.Ordinal);
    }

    // Presses the button as the browser would: through the component, so it renders again.
    private sealed class Made : IComponentActivator
    {
        private IComponent? component;

        public IComponent CreateInstance(Type componentType) => component = (IComponent)Activator.CreateInstance(componentType)!;

        public Task PressAsync()
        {
            var press = typeof(ClearOfflineData).GetMethod("ClearAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
                .CreateDelegate<Func<Task>>(component);
            return ((IHandleEvent)component!).HandleEventAsync(new EventCallbackWorkItem(press), null);
        }
    }
}
