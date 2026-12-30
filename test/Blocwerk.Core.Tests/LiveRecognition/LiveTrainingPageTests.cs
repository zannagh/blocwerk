// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Recognition.Live;
using Blocwerk.Core.Tests.EditorCopies;
using Blocwerk.Core.WallTraining;
using Blocwerk.Web.Components.Pages.WallTraining;
using Blocwerk.Web.State;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using NSubstitute;
using LiveView = Blocwerk.Web.Components.Shared.Live.LiveRecognition;

namespace Blocwerk.Core.Tests.LiveRecognition;

/// <summary>The training page around the live view: it keeps the photo until the viewer goes on, then opens the labels.</summary>
public sealed class LiveTrainingPageTests
{
    private readonly RecognitionPreviews previews = new();
    private readonly LiveViewBrowser browser = new() { State = "ended" };
    private TrainingDraft draft = new(new TrainingLabels(), 1, TrainingDetectionState.Running, null, Editable: true);

    static LiveTrainingPageTests() => LiveView.Every = TimeSpan.FromMilliseconds(20);

    [Fact]
    public async Task TheLabels_OpenOnlyWhenTheViewerGoesOn()
    {
        var drafts = Substitute.For<ITrainingDraftService>();
        drafts.GetAsync(default).ReturnsForAnyArgs(_ => draft);
        await using var copy = await PageCopy.OpenAsync<TrainingLabelEditor>(
            _ => new Dictionary<string, object?> { [nameof(TrainingLabelEditor.ProjectId)] = EditorWall.WallId },
            services => services.AddSingleton(drafts)
                .AddSingleton(previews)
                .AddSingleton<IJSRuntime>(new LiveOrPageBrowser(browser, services.Select(s => s.ImplementationInstance).OfType<IJSRuntime>().Single()))
                .AddSingleton(new TrainingMergeSplitService(null!))
                .AddSingleton(new CircuitEditFlush(new EditFlushHub(NullLogger<EditFlushHub>.Instance))));
        Assert.Contains("Detecting holds.", copy.Page.Html, StringComparison.Ordinal);

        using var run = previews.Begin(EditorWall.WallId);
        await UntilAsync(copy, p => p.Elements.Any(e => e["data-live"] == "photo"));
        run.Detected([new(0.5, 0.5, 0.05, null, 0.9, 0.1, 0.08)], []);
        run.Done();
        draft = draft with { Detection = TrainingDetectionState.Done };
        await UntilAsync(copy, p => p.Button("Look it over") is not null);
        Assert.DoesNotContain(copy.Page.Elements, e => e["class"] == "layer-switch");

        await copy.PressAsync("Look it over");

        Assert.Contains(copy.Page.Elements, e => e["class"] == "layer-switch");
        Assert.DoesNotContain(copy.Page.Elements, e => e["data-live"] == "photo");
    }

    private static async Task UntilAsync(PageCopy copy, Func<LivePage, bool> met)
    {
        for (var i = 0; i < 500 && !met(copy.Page); i++)
        {
            await Task.Delay(20);
            await copy.LookAsync("later");
        }

        Assert.True(met(copy.Page), "It did not happen within ten seconds.");
    }

    /// <summary>The live view's script, and the page's own browser for everything else.</summary>
    private sealed class LiveOrPageBrowser(LiveViewBrowser live, IJSRuntime other) : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            identifier == "import" && args is ["/js/live-recognition.js"]
                ? live.InvokeAsync<TValue>(identifier, cancellationToken, args)
                : other.InvokeAsync<TValue>(identifier, cancellationToken, args);
    }
}
