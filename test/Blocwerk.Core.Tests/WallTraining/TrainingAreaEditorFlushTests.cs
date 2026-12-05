// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining;
using Blocwerk.Web.Components.Pages.WallTraining;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>The area editor's pre-deploy save on a rendered editor.</summary>
public sealed class TrainingAreaEditorFlushTests
{
    [Fact]
    public async Task DrawnAreas_AreSaved_OrReportedNotSaved()
    {
        Assert.Equal(EditFlushOutcome.NothingToSave, await FlushAsync(draw: false, (_, _) => Task.FromResult(true)));
        Assert.Equal(EditFlushOutcome.SavedOnServer, await FlushAsync(draw: true, (_, _) => Task.FromResult(true)));
        Assert.Equal(EditFlushOutcome.NotSaved, await FlushAsync(draw: true, (_, _) => Task.FromResult(false)));
    }

    [Fact]
    public async Task WhileTheOwnersSaveRuns_TheFlushLeavesItToThatSave()
    {
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var saves = 0;
        await using var services = Services();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var (first, second) = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var editor = await RenderAsync(renderer, (_, _) => { saves++; return release.Task; });
            editor.BoxDrawn(0.1, 0.1, 0.3, 0.3);
            var running = editor.FlushAsync();
            var during = await editor.FlushAsync();
            release.SetResult(true);
            return (await running, during);
        });

        Assert.Equal(EditFlushOutcome.SavedOnServer, first);
        Assert.Equal(EditFlushOutcome.NothingToSave, second);
        Assert.Equal(1, saves);
    }

    private static async Task<EditFlushOutcome> FlushAsync(bool draw, Func<IReadOnlyList<TrainingArea>, bool, Task<bool>> save)
    {
        await using var services = Services();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var editor = await RenderAsync(renderer, save);
            if (draw)
            {
                editor.BoxDrawn(0.1, 0.1, 0.3, 0.3);
            }

            return await editor.FlushAsync();
        });
    }

    private static async Task<TrainingAreaEditor> RenderAsync(HtmlRenderer renderer, Func<IReadOnlyList<TrainingArea>, bool, Task<bool>> save)
    {
        var setup = new AreaHost.Parameters(save);
        await renderer.RenderComponentAsync<AreaHost>(ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(AreaHost.Setup)] = setup }));
        return setup.Editor!;
    }

    private static ServiceProvider Services()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Substitute.For<IJSRuntime>());
        return services.BuildServiceProvider();
    }

    /// <summary>Renders one editable area editor on an empty draft.</summary>
    private sealed class AreaHost : ComponentBase
    {
        [Parameter]
        public Parameters Setup { get; set; } = null!;

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<TrainingAreaEditor>(0);
            builder.AddComponentParameter(1, nameof(TrainingAreaEditor.Labels), TrainingLabels.Empty);
            builder.AddComponentParameter(2, nameof(TrainingAreaEditor.Editable), true);
            builder.AddComponentParameter(3, nameof(TrainingAreaEditor.PhotoUrl), "/photo.jpg");
            builder.AddComponentParameter(4, nameof(TrainingAreaEditor.OnSave), Setup.Save);
            builder.AddComponentReferenceCapture(5, editor => Setup.Editor = (TrainingAreaEditor)editor);
            builder.CloseComponent();
        }

        public sealed class Parameters(Func<IReadOnlyList<TrainingArea>, bool, Task<bool>> save)
        {
            public Func<IReadOnlyList<TrainingArea>, bool, Task<bool>> Save => save;

            public TrainingAreaEditor? Editor { get; set; }
        }
    }
}
