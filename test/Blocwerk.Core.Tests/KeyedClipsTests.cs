// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.EditorCopies;
using Blocwerk.Core.Tests.PageReads;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>A report opened on a clip stays with that clip when the strip reads again and another clip comes before it.</summary>
public sealed class KeyedClipsTests
{
    [Fact]
    public async Task ANewClip_DoesNotTakeOverTheOpenReport()
    {
        var (ann, bea, cee) = (Clip("Ann"), Clip("Bea"), Clip("Cee"));
        var videos = Substitute.For<IBetaVideoService>();
        var reads = 0;
        videos.GetVideosAsync(default).ReturnsForAnyArgs(_ => Task.FromResult(new List<BetaVideoInfo>(reads++ == 0 ? [ann, bea] : [cee, ann, bea])));
        var services = new ServiceCollection().AddLogging().AddSingleton(videos).AddSingleton(new BlocwerkSettings());
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new LivePageRenderer(new LoggedServices(provider, new CallLog())) { CanFocus = true };
        var strip = new Strip();
        var given = ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(Host.Strip)] = strip });
        await renderer.OpenAsync<Host>(given);

        await PressAsync(renderer, e => e["class"] == "content-menu-item" && e.Inner == "Report");
        await renderer.Dispatcher.InvokeAsync(strip.Videos!.ReloadAsync);
        await renderer.GiveAsync(given);
        Assert.Contains("Beta by Cee", (await renderer.ReadAsync()).Html, StringComparison.Ordinal);
        await FireFirstAsync(renderer, e => e.Tag == "input" && e["name"] == "report-reason", "change", new ChangeEventArgs { Value = true });
        await FireFirstAsync(renderer, e => e.Tag == "form", "submit", EventArgs.Empty);

        Assert.Contains("Also block Ann", (await renderer.ReadAsync()).Html, StringComparison.Ordinal);
        await PressAsync(renderer, e => e.Tag == "button" && e.Inner == "Done");

        var html = (await renderer.ReadAsync()).Html;
        Assert.DoesNotContain("Beta by Ann", html, StringComparison.Ordinal);
        Assert.Contains("Beta by Cee", html, StringComparison.Ordinal);
    }

    private static BetaVideoInfo Clip(string uploader) => new(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), uploader, DateTimeOffset.UnixEpoch, "video/mp4", 1, false, false, BetaVideoEncodingStatus.Ready);

    private static Task PressAsync(LivePageRenderer renderer, Func<LiveElement, bool> which) =>
        FireFirstAsync(renderer, which, "click", new MouseEventArgs());

    private static async Task FireFirstAsync(LivePageRenderer renderer, Func<LiveElement, bool> which, string name, EventArgs args)
    {
        var element = (await renderer.ReadAsync()).Elements.First(which);
        await renderer.FireAsync(element, name, args);
    }

    private sealed class Strip
    {
        public BoulderBetaVideos? Videos { get; set; }
    }

    // Keeps hold of the strip, to have it read again and drawn again as the boulder page does.
    private sealed class Host : ComponentBase
    {
        [Parameter] public Strip Strip { get; set; } = default!;

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<BoulderBetaVideos>(0);
            builder.AddAttribute(1, nameof(BoulderBetaVideos.CurrentUserId), Guid.Parse("11111111-1111-1111-1111-111111111111"));

            // Another boulder's clips, which the strip passes over: an object handed in anew, so that it is drawn again.
            builder.AddAttribute(2, nameof(BoulderBetaVideos.First), new BetaVideosRead(Guid.NewGuid(), []));
            builder.AddComponentReferenceCapture(3, value => Strip.Videos = (BoulderBetaVideos)value);
            builder.CloseComponent();
        }
    }
}
