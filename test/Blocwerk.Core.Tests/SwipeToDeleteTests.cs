// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The markup of <see cref="SwipeToDelete"/>: the row in its slot, and a named button beside it for keyboard and screen
/// reader. The gesture itself is test/js/swipe-delete.test.mjs and test/browser/tests/swipe-delete.spec.mjs.
/// </summary>
public sealed class SwipeToDeleteTests
{
    [Fact]
    public async Task TheRow_ComesWithANamedDeleteButton_AndNoQuestionYet()
    {
        var html = await RenderAsync(disabled: false);

        Assert.Contains("<span>the row</span>", html);
        Assert.Contains("<button type=\"button\" class=\"swipe-delete-bin\" aria-label=\"Delete the thing\"", html);
        Assert.DoesNotContain("Really?", html);
    }

    [Fact]
    public async Task Disabled_KeepsTheRowsElements_WithoutTheButton()
    {
        var html = await RenderAsync(disabled: true);

        Assert.Contains("is-disabled", html);
        Assert.Contains("<span>the row</span>", html);
        Assert.DoesNotContain("<button", html);
    }

    private static async Task<string> RenderAsync(bool disabled)
    {
        await using var services = new ServiceCollection().AddSingleton(Substitute.For<IJSRuntime>()).BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var parameters = new Dictionary<string, object?>
        {
            [nameof(SwipeToDelete.ChildContent)] = (RenderFragment)(b => b.AddMarkupContent(0, "<span>the row</span>")),
            [nameof(SwipeToDelete.DeleteLabel)] = "Delete the thing",
            [nameof(SwipeToDelete.Question)] = "Really?",
            [nameof(SwipeToDelete.Disabled)] = disabled,
        };
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<SwipeToDelete>(ParameterView.FromDictionary(parameters))).ToHtmlString());
    }
}
