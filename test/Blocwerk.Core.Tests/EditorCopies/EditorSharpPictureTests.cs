// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services.ScanView;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>The sharp picture of the wall's scan in the editor: only on a panel that has one, and it can be switched off.</summary>
public sealed class EditorSharpPictureTests
{
    private const string LayerClass = "scan-zoom-layer";
    private const string Switch = "Sharp picture";

    [Fact]
    public async Task AScannedPanel_HasTheLayer_JustAboveThePhoto_AndASwitch_ThatIsOn()
    {
        await using var copy = await EditorPlaces.PanelAsync(With(Scans("a")));

        var html = copy.Page.Html;
        var (photo, layer, holds) = (
            html.IndexOf("class=\"wall-photo\"", StringComparison.Ordinal),
            html.IndexOf(LayerClass, StringComparison.Ordinal),
            html.IndexOf("class=\"hold-overlay\"", StringComparison.Ordinal));
        Assert.True(photo < layer && layer < holds);
        Assert.Contains("\"photoSha\":\"a\"", Layer(copy)!["data-bw-scan"], StringComparison.Ordinal);
        Assert.Contains("bwScanZoom.refresh", copy.Written, StringComparison.Ordinal);
        await copy.PressAsync("Layers and highlights");
        Assert.True(SwitchBox(copy)!.Attributes.ContainsKey("checked"));
    }

    [Fact]
    public async Task SwitchedOff_TheLayerGoes_AndTheDeviceRemembers_AndItComesBack()
    {
        await using var copy = await EditorPlaces.PanelAsync(With(Scans("a")));
        await copy.PressAsync("Layers and highlights");

        await FlipAsync(copy);

        Assert.Null(Layer(copy));
        Assert.False(SwitchBox(copy)!.Attributes.ContainsKey("checked"));
        Assert.Contains(".z0.", copy.Written, StringComparison.Ordinal);

        await FlipAsync(copy);
        Assert.NotNull(Layer(copy));
    }

    [Fact]
    public async Task TodaysToolbar_HasTheSwitch_Too()
    {
        await using var copy = await EditorPlaces.PanelAsync(services =>
        {
            With(Scans("a"))(services);
            OldFace.SwitchOn(services);
        });

        await copy.PressAsync(Switch);

        Assert.Null(Layer(copy));
    }

    [Fact]
    public async Task AWallWithoutAScan_HasNoLayerNoSwitchAndNoScriptCall()
    {
        await using var copy = await EditorPlaces.PanelAsync();

        await copy.PressAsync("Layers and highlights");

        Assert.Null(Layer(copy));
        Assert.Null(SwitchBox(copy));
        Assert.DoesNotContain("bwScanZoom", copy.Written, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TrainingBorderAndOneOutline_NeverAsk_AndHaveNoLayer()
    {
        var scans = Scans("a");
        foreach (var open in new Func<Task<PageCopy>>[]
        {
            () => EditorPlaces.TrainingAsync(With(scans)),
            () => EditorPlaces.BorderOnlyAsync(With(scans)),
            () => EditorPlaces.AdjustShapeAsync(With(scans)),
            () => EditorPlaces.SinglePhotoAsync(editing: true, admin: true, more: With(scans)),
        })
        {
            await using var copy = await open();
            Assert.Null(Layer(copy));
        }

        Assert.Empty(scans.ReceivedCalls());
    }

    [Fact]
    public async Task AfterACrop_TheSourcesAreReadAgain()
    {
        var scans = Scans("before", "after");
        Dictionary<string, object?> parameters = [];
        await using var copy = await PageCopy.OpenAsync<WallPhotoEditor>(
            page => parameters = EditorPlaces.Panel(page, EditorWall.Panel, EditorWall.Holds()), With(scans));

        await copy.GiveAsync("the same photo", parameters);
        parameters[nameof(WallPhotoEditor.PhotoUrlOverride)] = "/photo-of-the-panel?cropped";
        await copy.GiveAsync("cropped", parameters);

        Assert.Contains("\"photoSha\":\"after\"", Layer(copy)!["data-bw-scan"], StringComparison.Ordinal);
        await scans.Received(2).GetAsync(EditorWall.WallId);
    }

    [Fact]
    public async Task APageThatDrawsAgainWhileTheReadRuns_DoesNotAskTwice()
    {
        var scans = Substitute.For<IScanViewService>();
        var answer = new TaskCompletionSource<ScanViewDocument?>();
        scans.GetAsync(default).ReturnsForAnyArgs(answer.Task);
        Dictionary<string, object?> parameters = [];
        await using var copy = await PageCopy.OpenAsync<WallPhotoEditor>(
            page =>
            {
                parameters = EditorPlaces.Panel(page, EditorWall.Panel, EditorWall.Holds());
                return new Dictionary<string, object?>(parameters) { [nameof(WallPhotoEditor.ScanPanelId)] = null };
            },
            With(scans));

        var asked = copy.SendAsync(parameters);
        var drawnAgain = copy.SendAsync(parameters);
        answer.SetResult(Document("a"));
        await Task.WhenAll(asked, drawnAgain);
        await copy.LookAsync("read");

        Assert.NotNull(Layer(copy));
        await scans.Received(1).GetAsync(EditorWall.WallId);
    }

    private static Action<IServiceCollection> With(IScanViewService scans) => services => services.AddSingleton(scans);

    /// <summary>A scan of the panel; each read gives the next photo's tiles.</summary>
    private static IScanViewService Scans(params string[] photos)
    {
        var scans = Substitute.For<IScanViewService>();
        var documents = photos.Select(Document).ToArray();
        scans.GetAsync(default).ReturnsForAnyArgs(documents[0], documents[1..]);
        return scans;
    }

    private static ScanViewDocument? Document(string photo)
    {
        var levels = new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["1"] = new Dictionary<string, string> { ["0_0"] = "tile" },
        };
        var panel = new ScanViewPanel(EditorWall.Panel, photo, 1000, 1000, 1000, [1.5, 3], levels, null);
        return new ScanViewDocument(1, EditorWall.WallId, [panel], null);
    }

    private static LiveElement? Layer(PageCopy copy) => copy.Page.Elements.FirstOrDefault(e => e["class"] == LayerClass);

    private static LiveElement? SwitchBox(PageCopy copy)
    {
        var elements = copy.Page.Elements.ToList();
        var label = elements.FindIndex(e => e.Tag == "label" && e.Text == Switch);
        return label < 0 ? null : elements[label + 1];
    }

    private static Task FlipAsync(PageCopy copy) =>
        copy.FireAsync("flip the sharp picture", "change", _ => SwitchBox(copy), new ChangeEventArgs());
}
