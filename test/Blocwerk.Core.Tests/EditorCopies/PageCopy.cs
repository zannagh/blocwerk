// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Runtime.CompilerServices;
using Blocwerk.Core.Tests.OverlaySnapshots;
using Blocwerk.Web.Components.Shared.Toolbar;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>
/// A page in use, written down: its whole HTML once, then after every step what changed in it, the keys it claims, what
/// it handed to its host, and what it asked of our services and the browser's scripts. The result is compared with a stored copy taken before the editor was rebuilt.
/// <c>BLOCWERK_WRITE_EDITOR_COPIES=1</c> writes the copies instead; never do that to make a change pass.
/// </summary>
internal sealed class PageCopy : IAsyncDisposable
{
    private const string WriteVariable = "BLOCWERK_WRITE_EDITOR_COPIES";

    private readonly CopyText text = new();
    private readonly List<string> written = [];
    private readonly List<string> handedOver = [];
    private readonly PageBrowser browser;
    private readonly PageServices services;
    private readonly LivePageRenderer renderer;
    private List<string> shown = [];
    private string keys = string.Empty;
    private Type component = typeof(IComponent);

    private PageCopy(PageBrowser browser, PageServices services)
    {
        (this.browser, this.services) = (browser, services);
        renderer = new LivePageRenderer(services);
    }

    /// <summary>The page as it is now.</summary>
    public LivePage Page { get; private set; } = new(string.Empty, []);

    /// <summary>The keys the page claims from the browser now.</summary>
    public IReadOnlyList<string> Keys => browser.Keys.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Everything written so far: the steps, what was asked of services and scripts, and the page's changes.</summary>
    public string Written => string.Join('\n', written);

    /// <summary>The rendered component.</summary>
    public object Component { get; private set; } = null!;

    /// <summary>Opens <typeparamref name="T"/>; <paramref name="parameters"/> gets this copy, to write down what the page hands over.</summary>
    public static async Task<PageCopy> OpenAsync<T>(
        Func<PageCopy, Dictionary<string, object?>> parameters, Action<IServiceCollection>? more = null, bool phone = false)
        where T : IComponent
    {
        var browser = new PageBrowser { IsPhone = phone };
        var copy = new PageCopy(browser, await PageServices.CreateAsync(browser, more));
        copy.component = typeof(T);
        await copy.renderer.OpenAsync<OverlaySnapshotHost>(copy.Given(parameters(copy)));
        await copy.WriteAsync("opened");
        return copy;
    }

    /// <summary>A callback of the host: writes down that it was called and with what.</summary>
    public EventCallback<TValue> Host<TValue>(string name, Func<TValue, string>? describe = null) =>
        EventCallback.Factory.Create<TValue>(this, value => HandOver(name, describe is null ? $"{value}" : describe(value)));

    /// <summary>A callback of the host without a value.</summary>
    public EventCallback Host(string name) => EventCallback.Factory.Create(this, () => HandOver(name, string.Empty));

    /// <summary>Writes down that the page handed <paramref name="what"/> to <paramref name="name"/>.</summary>
    public void HandOver(string name, string what) => handedOver.Add($"> {name} {text.Steady(what)}".TrimEnd());

    /// <summary>Presses the button whose title or text begins with <paramref name="label"/>.</summary>
    public Task PressAsync(string label) =>
        FireAsync($"press \"{label}\"", "click", p => p.Button(label), new MouseEventArgs { Detail = 1 });

    /// <summary>
    /// Presses the button as the browser still shows it, <paramref name="times"/> times: <paramref name="ahead"/> has happened,
    /// but what it changed on the page is not there yet.
    /// </summary>
    public async Task PressBehindAsync(string label, Func<Task> ahead, int times = 1)
    {
        var button = Page.Button(label);
        var shown = new TaskCompletionSource();
        renderer.Shown = shown.Task;
        await ahead();
        for (var i = 0; i < times; i++)
        {
            await FireAsync($"press \"{label}\" behind", "click", _ => button, new MouseEventArgs { Detail = i + 1 });
        }

        renderer.Shown = Task.CompletedTask;
        shown.SetResult();
    }

    /// <summary>Presses it only when it is there and can be pressed.</summary>
    public Task PressIfThereAsync(string label) =>
        Page.Button(label) is { } button && !button.Attributes.ContainsKey("disabled") ? PressAsync(label) : Task.CompletedTask;

    /// <summary>Taps a hold.</summary>
    public Task TapAsync(Guid hold, string name = "hold") =>
        FireAsync(
            $"tap {name}",
            "click",
            p => p.Find("click", e => e["data-hold"] == hold.ToString()),
            new MouseEventArgs { Detail = 1, ClientX = 500, ClientY = 500 });

    /// <summary>Raises an event on the first element that fits.</summary>
    public async Task FireAsync(string step, string name, Func<LivePage, LiveElement?> find, EventArgs args)
    {
        var element = find(Page) ?? throw new InvalidOperationException($"Nothing on the page to {step}.");
        if (name == "click" && element.Events.ContainsKey("toolpress"))
        {
            // As wall-tool-press.js does: the click says what was shown.
            (name, args) = ("toolpress", new ToolPressEventArgs { WasOn = element["aria-pressed"] == "true" });
        }

        await renderer.FireAsync(element, name, args);
        await WriteAsync(step);
    }

    /// <summary>
    /// Raises an event whose handler waits for the page itself, such as a way out that asks first. Nothing is written down:
    /// answer on the page after <see cref="LookAsync"/>, then await this.
    /// </summary>
    public Task BeginAsync(string name, Func<LivePage, LiveElement?> find, EventArgs args) =>
        renderer.FireAsync(find(Page) ?? throw new InvalidOperationException($"Nothing on the page to {name}."), name, args);

    /// <summary>Reads the page as it is now.</summary>
    public Task LookAsync(string step) => WriteAsync(step);

    /// <summary>Changes a field: the element whose tag and attributes fit, to <paramref name="value"/>.</summary>
    public Task SetAsync(string step, string name, Func<LiveElement, bool> fits, object value) =>
        FireAsync(step, name, p => p.Find(name, fits), new ChangeEventArgs { Value = value });

    /// <summary>Calls the component as the browser's script or the page around it does.</summary>
    public async Task CallAsync<T>(string step, Func<T, Task<string>> call)
    {
        handedOver.Add("= " + text.Steady(await renderer.Dispatcher.InvokeAsync(() => call((T)Component))));
        await WriteAsync(step);
    }

    /// <summary>The host gives the page new values, as after a save or for another panel: all of them, as Blazor does.</summary>
    public async Task GiveAsync(string step, Dictionary<string, object?> parameters)
    {
        await renderer.GiveAsync(Given(parameters));
        await WriteAsync(step);
    }

    /// <summary>
    /// Gives new values without writing anything down, for a page that waits for one of our services: answer it, await
    /// this, then <see cref="LookAsync"/>.
    /// </summary>
    public Task SendAsync(Dictionary<string, object?> parameters) => renderer.GiveAsync(Given(parameters));

    /// <summary>Presses a key, by the way the browser's script reports it.</summary>
    public Task KeyAsync(string key) => ScriptAsync($"key {key}", "OnShortcut", key);

    /// <summary>A script calls <paramref name="method"/> on what the page gave it.</summary>
    public async Task ScriptAsync(string step, string method, params object?[] args)
    {
        await renderer.Dispatcher.InvokeAsync(() => browser.AnswerAsync(method, args));
        await WriteAsync(step);
    }

    /// <summary>Does <paramref name="what"/> the next time the page waits for the browser to say whether it is a phone.</summary>
    public void WhilePhoneIsAsked(Func<Task> what) => browser.WhilePhoneIsAsked = async () =>
    {
        await WriteAsync("asks for the phone");
        await what();
    };

    /// <summary>Leaves the page: writes down what it still calls while it closes, such as taking back what it registered.</summary>
    public async Task CloseAsync()
    {
        await renderer.DisposeAsync();
        written.Add("## closed");
        WriteCalls();
    }

    /// <summary>Compares everything written so far with the stored copy <paramref name="name"/>.</summary>
    public void AssertMatches(string name, [CallerFilePath] string source = "")
    {
        var path = Path.Combine(Path.GetDirectoryName(source)!, "Copies", name + ".txt");
        var now = string.Join('\n', written) + "\n";
        if (Environment.GetEnvironmentVariable(WriteVariable) == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, now);
            return;
        }

        Assert.True(File.Exists(path), $"No copy {name}.txt; it is taken from the editor as it was before the rebuild only.");
        Assert.Equal(File.ReadAllText(path), now);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await renderer.DisposeAsync();
        await services.DisposeAsync();
    }

    private ParameterView Given(Dictionary<string, object?> parameters) => ParameterView.FromDictionary(new Dictionary<string, object?>
    {
        [nameof(OverlaySnapshotHost.Component)] = component,
        [nameof(OverlaySnapshotHost.Values)] = parameters,
        [nameof(OverlaySnapshotHost.Rendered)] = (Action<object>)(c => Component = c),
    });

    private async Task WriteAsync(string step)
    {
        Page = await renderer.ReadAsync();
        var lines = text.Lines(Page.Html);
        written.Add($"## {step}");
        written.AddRange(handedOver);
        handedOver.Clear();
        WriteCalls();
        if (browser.Keys != keys)
        {
            keys = browser.Keys;
            written.Add($"keys: {keys}");
        }

        written.AddRange(shown.Count == 0 ? lines : CopyText.Changes(shown, lines));
        shown = lines;
    }

    private void WriteCalls()
    {
        written.AddRange(services.TakeCalls().Select(c => "service: " + text.Steady(c)));
        written.AddRange(browser.TakeCalls().Select(c => "script: " + text.Steady(c)));
    }
}
