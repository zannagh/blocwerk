// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared.HoldTools;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>Why a merge or a split did not work stands on the editor's bar as an error, not as one of its faint hints.</summary>
public sealed class HoldToolRefusalTests
{
    private const string Reason = "That does not work.";

    [Fact]
    public async Task AMergeThatIsRefused() =>
        AssertError(await RenderAsync<HoldMergeRow>(new HoldMergeToolState { Refusal = Reason }), Reason);

    [Fact]
    public async Task ASplitThatFailedBeforeAHoldWasPicked() =>
        AssertError(await RenderAsync<HoldSplitRow>(new HoldSplitToolState { Error = Reason }), Reason);

    [Fact]
    public async Task ACutThatFailed() =>
        AssertError(await RenderAsync<HoldSplitRow>(new HoldSplitToolState { HoldId = Guid.NewGuid(), Error = Reason }), $"{Reason} Draw again.");

    [Fact]
    public async Task ACutThatIsRefused() =>
        AssertError(
            await RenderAsync<HoldSplitRow>(new HoldSplitToolState { HoldId = Guid.NewGuid(), Preview = new HoldSplitPreview(Reason, null, null, []) }),
            $"{Reason} Draw again.");

    // A row with styles of its own has their scope attribute on the element as well.
    private static void AssertError(string html, string text) =>
        Assert.Matches($"<span class=\"option-hint error\" role=\"alert\"[^>]*>{Regex.Escape(text)}</span>", html);

    private static async Task<string> RenderAsync<TRow>(object state)
        where TRow : IComponent
    {
        await using var services = new ServiceCollection().AddSingleton(Substitute.For<IJSRuntime>()).BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?> { ["State"] = state });
        return await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<TRow>(parameters)).ToHtmlString());
    }
}
