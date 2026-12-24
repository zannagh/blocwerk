// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Grades;

/// <summary>The grade picker and the lap grades under it, wired as in the boulder's edit form, with what the form would save.</summary>
internal sealed partial class GradeForm : IComponentActivator, IAsyncDisposable
{
    private readonly ServiceProvider services;
    private readonly HtmlRenderer renderer;
    private readonly List<IComponent> made = [];
    private HtmlRootComponent root;

    private GradeForm()
    {
        services = new ServiceCollection().AddSingleton<IComponentActivator>(this).BuildServiceProvider();
        renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
    }

    /// <summary>The grade the form would save.</summary>
    public string? Grade => Host.Grade;

    /// <summary>The lap grades the form would save.</summary>
    public List<string> Laps => Host.Laps;

    private FormHost Host => made.OfType<FormHost>().Single();

    public static async Task<GradeForm> OpenAsync(string? grade, params string[] laps)
    {
        var form = new GradeForm();
        var start = ParameterView.FromDictionary(new Dictionary<string, object?> { ["Grade"] = grade, ["Laps"] = laps.ToList() });
        form.root = await form.renderer.Dispatcher.InvokeAsync(() => form.renderer.RenderComponentAsync<FormHost>(start));
        return form;
    }

    public Task ScaleAsync(bool font) => CallAsync<GradePicker>("SetScale", font);

    public Task PickAsync(string label) => CallAsync<GradePicker>("OnGradeChanged", new ChangeEventArgs { Value = label });

    public Task PickLapAsync(int index, string label) => CallAsync<LapGradesEditor>("SetAsync", index, label);

    public Task CircuitAsync(bool on) => CallAsync<LapGradesEditor>("ToggleAsync", new ChangeEventArgs { Value = on });

    public Task AddLapAsync() => CallAsync<LapGradesEditor>("AddAsync");

    /// <summary>The labels the selects show, the grade's first; each must be one of its options.</summary>
    public async Task<string> ShownAsync()
    {
        var html = WebUtility.HtmlDecode(await renderer.Dispatcher.InvokeAsync(() => root.ToHtmlString()));
        return string.Join(' ', Selects().Matches(html).Select(select =>
        {
            var value = select.Groups[1].Value;
            Assert.Contains($"<option value=\"{value}\"", select.Value);
            return value;
        }));
    }

    public IComponent CreateInstance(Type componentType)
    {
        var component = (IComponent)Activator.CreateInstance(componentType)!;
        made.Add(component);
        return component;
    }

    public async ValueTask DisposeAsync()
    {
        await renderer.DisposeAsync();
        await services.DisposeAsync();
    }

    [GeneratedRegex("<select[^>]* value=\"([^\"]*)\".*?</select>", RegexOptions.Singleline)]
    private static partial Regex Selects();

    // As a tap does: the component's own handler through the framework's event path, which draws the component again.
    private Task CallAsync<T>(string handler, params object[] arguments)
        where T : class, IHandleEvent, IComponent
    {
        var component = made.OfType<T>().Single();
        var method = typeof(T).GetMethod(handler, BindingFlags.Instance | BindingFlags.NonPublic)!;
        var tap = new EventCallbackWorkItem(() => (Task)method.Invoke(component, arguments)!);
        return renderer.Dispatcher.InvokeAsync(() => component.HandleEventAsync(tap, null));
    }

    private sealed class FormHost : ComponentBase
    {
        private bool? font;

        [Parameter]
        public string? Grade { get; set; }

        [Parameter]
        public List<string> Laps { get; set; } = [];

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<GradePicker>(0);
            builder.AddComponentParameter(1, "Value", Grade);
            builder.AddComponentParameter(2, "ValueChanged", EventCallback.Factory.Create<string?>(this, v => Grade = v));
            builder.AddComponentParameter(3, "UseFontChanged", EventCallback.Factory.Create<bool>(this, v => font = v));
            builder.AddComponentParameter(4, "DefaultUseFont", (bool?)true);
            builder.CloseComponent();
            builder.OpenComponent<LapGradesEditor>(5);
            builder.AddComponentParameter(6, "Grade", Grade);
            builder.AddComponentParameter(7, "Value", Laps);
            builder.AddComponentParameter(8, "ValueChanged", EventCallback.Factory.Create<List<string>>(this, v => Laps = v));
            builder.AddComponentParameter(9, "UseFont", font);
            builder.CloseComponent();
        }
    }
}
