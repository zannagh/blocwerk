// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Helpers;
using Blocwerk.Core.Tests.EditorCopies;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests;

/// <summary>Switching the grade scale converts both bounds, also when the owner draws again between the two.</summary>
public sealed class GradeRangePickerTests
{
    [Fact]
    public async Task SwitchingTheScale_ConvertsBothBounds()
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new LivePageRenderer(services);
        var bounds = new Bounds { Min = "V2", Max = "V5" };
        await renderer.OpenAsync<Owner>(ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(Owner.Bounds)] = bounds }));

        var font = (await renderer.ReadAsync()).Elements.Single(e => e.Tag == "button" && e.Inner == "Font");
        await renderer.FireAsync(font, "click", new MouseEventArgs());

        Assert.Equal("5+", bounds.Min);
        Assert.Equal("6C", bounds.Max);
    }

    private sealed class Bounds
    {
        public string? Min { get; set; }

        public string? Max { get; set; }
    }

    // Holds the bounds as the wall's filter card does: bound both ways, so each change draws the owner again.
    private sealed class Owner : ComponentBase
    {
        [Parameter] public Bounds Bounds { get; set; } = default!;

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<GradeRangePicker>(0);
            builder.AddAttribute(1, nameof(GradeRangePicker.Min), Bounds.Min);
            builder.AddAttribute(2, nameof(GradeRangePicker.MinChanged), EventCallback.Factory.Create<string?>(this, value => SaveAsync(() => Bounds.Min = value)));
            builder.AddAttribute(3, nameof(GradeRangePicker.Max), Bounds.Max);
            builder.AddAttribute(4, nameof(GradeRangePicker.MaxChanged), EventCallback.Factory.Create<string?>(this, value => SaveAsync(() => Bounds.Max = value)));
            builder.CloseComponent();
        }

        // The card saves its filters after each bound, which leaves time for a redraw before the next one is sent.
        private static async Task SaveAsync(Action keep)
        {
            keep();
            await Task.Yield();
        }
    }
}
