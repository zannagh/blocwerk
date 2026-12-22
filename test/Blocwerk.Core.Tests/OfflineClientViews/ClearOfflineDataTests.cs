// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Client.Layout;
using Blocwerk.Client.Store;
using Blocwerk.Core.Tests.OfflineClientStore;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.OfflineClientViews;

/// <summary>"Clear offline data": a clear that failed says so, until one works.</summary>
public sealed class ClearOfflineDataTests
{
    private const string Alert = "role=\"alert\"";

    [Theory]
    [InlineData(ClearResult.Failed, "Please try again.")]
    [InlineData(ClearResult.Reopen, "Close Blocwerk, open it again")]
    public async Task AClearThatLeftSomething_SaysSo_UntilOneWorks(ClearResult answer, string text)
    {
        var source = new FakeStoreSource { ClearAnswer = answer };
        await using var page = await PageAsync(new ClientStore(source));

        Assert.DoesNotContain(Alert, await page.HtmlAsync(), StringComparison.Ordinal);
        await page.PressAsync();
        var afterFailing = await page.HtmlAsync();
        source.ClearAnswer = ClearResult.Cleared;
        await page.PressAsync();

        Assert.Contains(Alert, afterFailing, StringComparison.Ordinal);
        Assert.Contains(text, afterFailing, StringComparison.Ordinal);
        Assert.DoesNotContain(" disabled", afterFailing, StringComparison.Ordinal);
        Assert.DoesNotContain(Alert, await page.HtmlAsync(), StringComparison.Ordinal);
    }

    /// <summary>The state changes with the clear, and another notice with a new button is drawn: it still says what happened.</summary>
    [Fact]
    public async Task ANewButton_StillShowsWhatHappened()
    {
        var source = new FakeStoreSource { ClearAnswer = ClearResult.Reopen };
        var store = new ClientStore(source);
        await store.ClearAsync();

        await using var page = await PageAsync(store);

        Assert.Contains(Alert, await page.HtmlAsync(), StringComparison.Ordinal);
    }

    /// <summary>A storage call that never answers leaves no "Clearing…" behind; once it does answer, the message goes.</summary>
    [Fact]
    public async Task AClearThatHangs_EndsInAnAnswer_AndALateOneReplacesIt()
    {
        var gate = new TaskCompletionSource();
        var source = new FakeStoreSource { ClearGate = gate, Snapshot = StoreSnapshot.Nothing("locked") };
        var store = new ClientStore(source) { ClearLimit = TimeSpan.FromMilliseconds(20) };
        await store.StartAsync();
        await using var page = await PageAsync(store);

        await page.PressAsync();
        var waiting = await page.HtmlAsync();
        var landed = new TaskCompletionSource();
        store.Changed += () =>
        {
            if (store.State == StoreState.Empty)
            {
                landed.TrySetResult();
            }
        };
        gate.SetResult();
        await landed.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Contains("longer than usual", waiting, StringComparison.Ordinal);
        Assert.DoesNotContain(" disabled", waiting, StringComparison.Ordinal);
        Assert.Equal(ClearResult.Cleared, store.Cleared);
        Assert.DoesNotContain(Alert, await page.HtmlAsync(), StringComparison.Ordinal);
    }

    /// <summary>The read after the clear can hang on the same storage.</summary>
    [Fact]
    public async Task AReadThatHangsAfterTheClear_HoldsNoAnswerBack()
    {
        var source = new FakeStoreSource { ClearAnswer = ClearResult.Failed, SnapshotGate = new TaskCompletionSource() };
        var store = new ClientStore(source) { ClearLimit = TimeSpan.FromMilliseconds(20) };

        Assert.Equal(ClearResult.Failed, await store.ClearAsync().WaitAsync(TimeSpan.FromSeconds(10)));
    }

    private static async Task<Page> PageAsync(ClientStore store)
    {
        var made = new Made();
        var services = new ServiceCollection().AddLogging().AddSingleton(store).AddSingleton<IComponentActivator>(made).BuildServiceProvider();
        var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var root = await renderer.Dispatcher.InvokeAsync(() => renderer.RenderComponentAsync<ClearOfflineData>());
        return new Page(services, renderer, root, made);
    }

    private sealed record Page(ServiceProvider Services, HtmlRenderer Renderer, HtmlRootComponent Root, Made Made) : IAsyncDisposable
    {
        public Task<string> HtmlAsync() => Renderer.Dispatcher.InvokeAsync(Root.ToHtmlString);

        public Task PressAsync() => Renderer.Dispatcher.InvokeAsync(Made.PressAsync);

        public async ValueTask DisposeAsync()
        {
            await Renderer.DisposeAsync();
            await Services.DisposeAsync();
        }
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
