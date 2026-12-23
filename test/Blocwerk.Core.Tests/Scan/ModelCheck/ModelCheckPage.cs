// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Tests.EditorCopies;
using Blocwerk.Core.Tests.Scan.Processing;
using Blocwerk.Web.Components.Pages.Walls;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Blocwerk.Core.Tests.Scan.ModelCheck;

/// <summary>The page that checks a scan's 3D model, in use over the real service.</summary>
internal sealed class ModelCheckPage : IAsyncDisposable
{
    private readonly ServiceProvider services;
    private readonly LivePageRenderer renderer;
    private readonly Address address = new();

    private ModelCheckPage(IWallScanProcessService processing)
    {
        services = new ServiceCollection().AddLogging().AddSingleton(processing)
            .AddSingleton<NavigationManager>(address).AddSingleton<IJSRuntime>(new PageBrowser()).BuildServiceProvider();
        renderer = new LivePageRenderer(services) { CanFocus = true };
    }

    /// <summary>Where the page led to, with whether it took its own place in the history; null while it stays.</summary>
    public (string Uri, bool Replaced)? WentTo => address.WentTo;

    /// <summary>Opens the page of the scenario's scan.</summary>
    public static async Task<ModelCheckPage> OpenAsync(FirstScanScenario s)
    {
        var page = new ModelCheckPage(s.Scan.Service);
        await page.renderer.OpenAsync<WallModelCheck>(ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(WallModelCheck.WallId)] = s.WallId, [nameof(WallModelCheck.ScanId)] = s.Scan.ScanId,
        }));
        return page;
    }

    /// <summary>What a person reads on the page.</summary>
    public async Task<string> TextAsync() => new LiveElement("page", new Dictionary<string, string>(), new Dictionary<string, ulong>()) { Inner = (await renderer.ReadAsync()).Html }.Text;

    /// <summary>Whether there is a button with this label.</summary>
    public async Task<bool> HasAsync(string button) => (await renderer.ReadAsync()).Button(button) is not null;

    /// <summary>Presses a button.</summary>
    public async Task PressAsync(string button) =>
        await renderer.FireAsync((await renderer.ReadAsync()).Button(button) ?? throw new InvalidOperationException($"No button {button}."), "click", new MouseEventArgs());

    /// <summary>Answers for the piece with this number.</summary>
    public async Task AnswerAsync(int piece, bool keep)
    {
        var both = (await renderer.ReadAsync()).Elements.Where(e => e.Tag == "input" && e["name"] == $"piece-{piece}").ToList();
        await renderer.FireAsync(both[keep ? 0 : 1], "change", new ChangeEventArgs { Value = "on" });
    }

    /// <summary>How many pieces have an answer.</summary>
    public async Task<int> AnsweredAsync() => (await renderer.ReadAsync()).Elements.Count(e => e["type"] == "radio" && e.Attributes.ContainsKey("checked"));

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await renderer.DisposeAsync();
        await services.DisposeAsync();
    }

    private sealed class Address : NavigationManager
    {
        public Address() => Initialize("http://localhost/", "http://localhost/walls");

        public (string Uri, bool Replaced)? WentTo { get; private set; }

        protected override void NavigateToCore(string uri, NavigationOptions options) => WentTo = (uri, options.ReplaceHistoryEntry);
    }
}
