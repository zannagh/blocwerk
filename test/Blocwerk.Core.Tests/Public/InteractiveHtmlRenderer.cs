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

    protected override IComponent ResolveComponentForRenderMode(
        Type componentType, int? parentComponentId, IComponentActivator componentActivator, IComponentRenderMode renderMode) =>
        componentActivator.CreateInstance(componentType);
}
