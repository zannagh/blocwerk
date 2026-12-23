// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Tests.AppleWeb;

/// <summary>The sentence on how to take Blocwerk off the Apple Account by hand: only where this server cannot do it.</summary>
public sealed class AppleRemovalHintTests : IDisposable
{
    private readonly AppleWebHarness harness = new();

    [Fact]
    public async Task ItIsThereWithoutAToken_AndGoneWithOne()
    {
        var user = await harness.AddUserAsync("Ada");
        Assert.DoesNotContain("<p", await RenderAsync(user.Id), StringComparison.Ordinal);

        await harness.Links.LinkSubjectAsync(user.Id, "001.sub");
        var said = await RenderAsync(user.Id);
        Assert.Contains("Unlinking or deleting here does not remove Blocwerk from your Apple Account.", said, StringComparison.Ordinal);
        Assert.Contains("href=\"https://support.apple.com/102571\"", said, StringComparison.Ordinal);

        await harness.Kept.KeepAsync("001.sub", AppleWebTestKeys.ServicesId, "refresh");
        Assert.DoesNotContain("<p", await RenderAsync(user.Id), StringComparison.Ordinal);
    }

    public void Dispose() => harness.Dispose();

    private async Task<string> RenderAsync(Guid userId)
    {
        await using var services = new ServiceCollection().AddLogging().AddSingleton(harness.Kept).BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<AppleRemovalHint>(
            ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(AppleRemovalHint.UserId)] = userId }))).ToHtmlString());
    }
}
