// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests;

/// <summary>What only the live page can answer is off in the finished HTML that comes first.</summary>
public class UntilLiveTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhatIsInside_IsOff_UntilThePageIsLive(bool live)
    {
        RenderFragment button = builder => builder.AddMarkupContent(0, "<button>End session</button>");
        await using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new InteractiveHtmlRenderer(services, interactive: live);

        var html = await renderer.RenderAsync<UntilLive>(new Dictionary<string, object?> { [nameof(UntilLive.ChildContent)] = button });

        Assert.Contains("<button>End session</button>", html);
        Assert.Equal(!live, html.Contains(" disabled", StringComparison.Ordinal));
        Assert.Equal(!live, html.Contains("Connecting", StringComparison.Ordinal));
    }
}
