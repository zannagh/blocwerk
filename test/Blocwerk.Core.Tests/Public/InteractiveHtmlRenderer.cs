// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.HtmlRendering.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Public;

/// <summary>Renders a page to HTML as a circuit would: interactive, so the page loads its data instead of "Loading...".</summary>
internal sealed class InteractiveHtmlRenderer(IServiceProvider services, bool interactive = true)
    : StaticHtmlRenderer(services, NullLoggerFactory.Instance)
{
    protected override RendererInfo RendererInfo => new("Server", interactive);

    public Task<string> RenderAsync<TPage>(Dictionary<string, object?> parameters)
        where TPage : IComponent =>
        Dispatcher.InvokeAsync(async () =>
        {
            var root = BeginRenderingComponent(typeof(TPage), ParameterView.FromDictionary(parameters));
            await root.QuiescenceTask;
            return root.ToHtmlString();
        });

    /// <summary>As <see cref="RenderAsync{TPage}"/>, but the page lives on: each call of the answer gives its HTML as it is then.</summary>
    public Task<Func<string>> RenderLiveAsync<TPage>(Dictionary<string, object?> parameters)
        where TPage : IComponent =>
        Dispatcher.InvokeAsync<Func<string>>(async () =>
        {
            var root = BeginRenderingComponent(typeof(TPage), ParameterView.FromDictionary(parameters));
            await root.QuiescenceTask;
            return () => Dispatcher.InvokeAsync(root.ToHtmlString).GetAwaiter().GetResult();
        });

    /// <summary>As <see cref="RenderLiveAsync{TPage}"/>, without waiting for what the page is still reading.</summary>
    public Task<Func<string>> BeginLiveAsync<TPage>(Dictionary<string, object?> parameters)
        where TPage : IComponent =>
        Dispatcher.InvokeAsync<Func<string>>(() =>
        {
            var root = BeginRenderingComponent(typeof(TPage), ParameterView.FromDictionary(parameters));
            return () => Dispatcher.InvokeAsync(root.ToHtmlString).GetAwaiter().GetResult();
        });

    protected override IComponent ResolveComponentForRenderMode(
        Type componentType, int? parentComponentId, IComponentActivator componentActivator, IComponentRenderMode renderMode) =>
        componentActivator.CreateInstance(componentType);
}
