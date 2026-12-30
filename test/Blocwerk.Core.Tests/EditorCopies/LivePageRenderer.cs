// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>
/// Renders a component as a circuit would (interactive, with <c>OnAfterRenderAsync</c>) and lets a test press what is on the
/// page. The framework's own HTML renderer has no events and leaves them out of the HTML; here every event an element
/// listens to is written as <c>on:click</c>, so a lost handler shows as well.
/// </summary>
internal sealed class LivePageRenderer(IServiceProvider services) : Renderer(services, NullLoggerFactory.Instance)
{
    private int root;

    /// <summary>The page can put the focus on an element; without it that fails, as the editor's stored copies have it.</summary>
    public bool CanFocus { get; init; }

    /// <summary>When the browser has what was rendered last. Until then it still shows, and can press, what was there before.</summary>
    public Task Shown { get; set; } = Task.CompletedTask;

    /// <inheritdoc />
    public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();

    /// <inheritdoc />
    protected override RendererInfo RendererInfo => new("Server", isInteractive: true);

    /// <summary>Renders <typeparamref name="T"/> and waits until it has loaded.</summary>
    public Task OpenAsync<T>(ParameterView parameters)
        where T : IComponent =>
        Dispatcher.InvokeAsync(() =>
        {
            if (CanFocus)
            {
                ElementReferenceContext ??= new WebElementReferenceContext(services.GetRequiredService<IJSRuntime>());
            }

            root = AssignRootComponentId(InstantiateComponent(typeof(T)));
            return RenderRootComponentAsync(root, parameters);
        });

    /// <summary>Gives the component new parameters and waits until it has loaded.</summary>
    public Task GiveAsync(ParameterView parameters) => Dispatcher.InvokeAsync(() => RenderRootComponentAsync(root, parameters));

    /// <summary>The page as it is now: its HTML and its elements.</summary>
    public Task<LivePage> ReadAsync() => Dispatcher.InvokeAsync(() =>
    {
        var html = new StringBuilder();
        var elements = new List<LiveElement>();
        WriteComponent(root, html, elements);
        return new LivePage(html.ToString(), elements);
    });

    /// <summary>Raises <paramref name="name"/> (as in <c>click</c>) on <paramref name="element"/> and waits for its handler.</summary>
    public Task FireAsync(LiveElement element, string name, EventArgs args) =>
        Dispatcher.InvokeAsync(() => DispatchEventAsync(element.Events[name], fieldInfo: null, args));

    /// <summary>A page that names its render mode runs here as it is: this renderer is the circuit.</summary>
    protected override IComponent ResolveComponentForRenderMode(
        Type componentType, int? parentComponentId, IComponentActivator componentActivator, IComponentRenderMode renderMode) =>
        componentActivator.CreateInstance(componentType);

    /// <inheritdoc />
    protected override void HandleException(Exception exception) => ExceptionDispatchInfo.Throw(exception);

    /// <inheritdoc />
    protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) => Shown;

    private void WriteComponent(int id, StringBuilder html, List<LiveElement> elements)
    {
        var frames = GetCurrentRenderTreeFrames(id);
        WriteFrames(frames.Array, 0, frames.Count, html, elements);
    }

    private void WriteFrames(RenderTreeFrame[] frames, int start, int end, StringBuilder html, List<LiveElement> elements)
    {
        for (var i = start; i < end;)
        {
            ref var frame = ref frames[i];
            switch (frame.FrameType)
            {
                case RenderTreeFrameType.Element:
                    WriteElement(frames, i, html, elements);
                    i += frame.ElementSubtreeLength;
                    break;
                case RenderTreeFrameType.Component:
                    WriteComponent(frame.ComponentId, html, elements);
                    i += frame.ComponentSubtreeLength;
                    break;
                case RenderTreeFrameType.Text:
                    html.Append(HtmlEncoder.Default.Encode(frame.TextContent));
                    i++;
                    break;
                case RenderTreeFrameType.Markup:
                    html.Append(frame.MarkupContent);
                    i++;
                    break;
                default:
                    // A region holds its frames right after itself; everything else draws nothing.
                    i++;
                    break;
            }
        }
    }

    private void WriteElement(RenderTreeFrame[] frames, int at, StringBuilder html, List<LiveElement> elements)
    {
        var tag = frames[at].ElementName;
        var end = at + frames[at].ElementSubtreeLength;
        var attributes = new Dictionary<string, string>();
        var events = new Dictionary<string, ulong>();
        html.Append('<').Append(tag);
        var i = at + 1;
        for (; i < end && frames[i].FrameType == RenderTreeFrameType.Attribute; i++)
        {
            WriteAttribute(frames[i], html, attributes, events);
        }

        html.Append('>');
        var inside = html.Length;
        var element = new LiveElement(tag, attributes, events);
        elements.Add(element);
        WriteFrames(frames, i, end, html, elements);
        element.Inner = html.ToString(inside, html.Length - inside);
        html.Append("</").Append(tag).Append('>');
    }

    private static void WriteAttribute(RenderTreeFrame frame, StringBuilder html, Dictionary<string, string> attributes, Dictionary<string, ulong> events)
    {
        if (frame.AttributeEventHandlerId != 0)
        {
            events[frame.AttributeName[2..]] = frame.AttributeEventHandlerId;
            html.Append(" on:").Append(frame.AttributeName.AsSpan(2));
            return;
        }

        if (frame.AttributeValue is null or false)
        {
            return;
        }

        var value = frame.AttributeValue is true ? string.Empty : frame.AttributeValue.ToString()!;
        attributes[frame.AttributeName] = value;
        html.Append(' ').Append(frame.AttributeName).Append("=\"").Append(HtmlEncoder.Default.Encode(value)).Append('"');
    }
}
