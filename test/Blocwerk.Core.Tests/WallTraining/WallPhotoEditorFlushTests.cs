// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>The editor's pre-deploy save on a rendered editor, with a host that refuses or takes the batch.</summary>
public sealed class WallPhotoEditorFlushTests
{
    [Fact]
    public async Task AHostThatRefusesADeleteOnlyBatch_IsReportedNotSaved()
    {
        var (outcome, sent) = await FlushAfterDeletingAsync(rejects: true);

        Assert.Equal(EditFlushOutcome.NotSaved, outcome.Outcome);
        Assert.Single(outcome.KeepDeleted);
        Assert.Single(sent.Single().Deleted);
    }

    [Fact]
    public async Task AHostThatTakesTheBatch_IsReportedSaved()
    {
        var (outcome, _) = await FlushAfterDeletingAsync(rejects: false);

        Assert.Equal(EditFlushOutcome.SavedOnServer, outcome.Outcome);
        Assert.Empty(outcome.KeepDeleted);
    }

    private static async Task<(WallFlushResult Outcome, List<WallPhotoEditor.BatchChanges> Sent)> FlushAfterDeletingAsync(bool rejects)
    {
        var hold = new Hold { Id = Guid.NewGuid(), X = 0.5, Y = 0.5, Radius = 0.05 };
        var sent = new List<WallPhotoEditor.BatchChanges>();
        await using var services = Services();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var host = new EditorHost.Parameters([hold], batch =>
            {
                sent.Add(batch);
                batch.Rejected = rejects;
            });
            await renderer.RenderComponentAsync<EditorHost>(ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(EditorHost.Setup)] = host }));
            var editor = host.Editor!;
            editor.RedraftKeptDecisions([hold.Id], []);
            return (await editor.FlushForDeployAsync(), sent);
        });
    }

    private static ServiceProvider Services()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Substitute.For<IJSRuntime>());
        services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor());
        services.AddSingleton(Substitute.For<IHoldMergeSplitService>());
        services.AddSingleton(Substitute.For<Blocwerk.Core.Services.ScanView.IScanViewService>());
        services.AddSingleton<Microsoft.EntityFrameworkCore.IDbContextFactory<Blocwerk.Core.Data.BlocwerkDbContext>>(
            new TestDbContextFactory(TestDbContextFactory.IsolatedDatabase()));
        services.AddSingleton<KeyboardShortcutGate>();
        services.AddSingleton(new Blocwerk.Core.Configuration.BlocwerkSettings());
        services.AddSingleton<NavigationManager>(new FixedNavigation());
        services.AddSingleton<ILogger<WallPhotoEditor>>(NullLogger<WallPhotoEditor>.Instance);
        return services.BuildServiceProvider();
    }

    /// <summary>A page address that never changes.</summary>
    private sealed class FixedNavigation : NavigationManager
    {
        public FixedNavigation() => Initialize("http://localhost/", "http://localhost/wall-training");

        protected override void NavigateToCore(string uri, NavigationOptions options)
        {
        }
    }

    /// <summary>Renders one editor that may edit the given holds and hands every batch to <see cref="Parameters.OnBatch"/>.</summary>
    private sealed class EditorHost : ComponentBase
    {
        [Parameter]
        public Parameters Setup { get; set; } = null!;

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<WallPhotoEditor>(0);
            builder.AddComponentParameter(1, nameof(WallPhotoEditor.Holds), Setup.Holds);
            builder.AddComponentParameter(2, nameof(WallPhotoEditor.CanEdit), true);
            builder.AddComponentParameter(3, nameof(WallPhotoEditor.HoldsOnly), true);
            builder.AddComponentParameter(
                4,
                nameof(WallPhotoEditor.OnBatchSave),
                EventCallback.Factory.Create<WallPhotoEditor.BatchChanges>(this, Setup.OnBatch));
            builder.AddComponentReferenceCapture(5, editor => Setup.Editor = (WallPhotoEditor)editor);
            builder.CloseComponent();
        }

        public sealed class Parameters(List<Hold> holds, Action<WallPhotoEditor.BatchChanges> onBatch)
        {
            public List<Hold> Holds => holds;

            public Action<WallPhotoEditor.BatchChanges> OnBatch => onBatch;

            public WallPhotoEditor? Editor { get; set; }
        }
    }
}
