// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using System.Runtime.CompilerServices;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Corrections;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Refresh.Review;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Web.Components.Pages.Walls;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.Components.Shared.HoldTools;
using Blocwerk.Web.Components.Shared.Refresh;
using Blocwerk.Web.Components.Shared.Refresh.Review;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using RefreshCheckAnswer = Blocwerk.Web.Components.Shared.Refresh.RefreshCheckAnswer;
using WallSegment = Blocwerk.Core.Entities.WallSegment;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Captures, the 3D model's corrections, markers, cropping and the wall update: a sentence written for the person is
/// shown as it is, the text of any other error is not.
/// </summary>
public class WallToolErrorTextTests
{
    private const string Ours = "Finish the wall update first.";
    private const string Again = "That did not work. Try again.";

    private static readonly WallRefreshView Run = (WallRefreshView)RuntimeHelpers.GetUninitializedObject(typeof(WallRefreshView));

    private readonly IWallCaptureService captures = Substitute.For<IWallCaptureService>();

    /// <summary>What an action can end with, and the text shown; null for the page's own sentence.</summary>
    public static TheoryData<Exception, string?> Failures => new()
    {
        { new UserFacingException(Ours), Ours },
        { new InvalidOperationException("relation \"WallCaptures\""), null },
        { new IOException("/data/captures/1.jpg"), null },
        { new TimeoutException("10.0.0.1:5432"), null },
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task EveryTool_SaysWhatFailed(Exception error, string? shown)
    {
        var glyphs = Substitute.For<IWallGlyphService>();
        glyphs.GetGlyphSettingsAsync(default).ReturnsForAnyArgs(new WallGlyphSettings(false, null));
        object[] services = [captures, glyphs, NoSegments()];
        Func<Task> failing = () => Task.FromException(error);

        async Task SaysAsync(ComponentBase tool, string otherwise) =>
            Assert.Equal(shown ?? otherwise, await PageActions.ShownAfterAsync(tool, "RunAsync", services, failing));

        await SaysAsync(new WallCapturePanel(), Again);
        await SaysAsync(new WallCapturePanelPicker(), "The photo could not be used as a panel photo. Please try again.");
        await SaysAsync(new WallMarkerSettings(), Again);
        await SaysAsync(new WallPhotoPrivacy(), Again);
        await SaysAsync(new PanelCropTool(), "The photo could not be cropped. Try again.");
        await SaysAsync(new WallMarkerPlanner(), Again);
        await SaysAsync(new WallRefresh(), Again);
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task TheModelsCorrections_SayWhatFailed(Exception error, string? shown)
    {
        Func<Task<GeometryCorrectionResult>> correction = () => Task.FromException<GeometryCorrectionResult>(error);

        Assert.Equal(shown ?? Again, await PageActions.ShownAfterAsync(new WallGeometryCorrections(), "RunAsync", [], correction));
        Assert.Equal(shown ?? Again, await PageActions.ShownAfterAsync(new Wall3D(), "CorrectAsync", [], correction));
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task ACapturesPhotoAndVideo_SayWhatFailed(Exception error, string? shown)
    {
        captures.AddPhotoAsync(default, default, default!, default).ThrowsAsyncForAnyArgs(error);
        captures.RemoveVideoAsync(default).ThrowsAsyncForAnyArgs(error);
        var file = Substitute.For<IBrowserFile>();
        file.Name.Returns("a.jpg");
        file.OpenReadStream(default, default).ReturnsForAnyArgs(_ => new MemoryStream([1]));
        var panel = new WallCapturePanel();
        typeof(WallCapturePanel).GetField("draft", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(panel, new WallCaptureDraft(Guid.NewGuid(), null, []));

        Assert.Equal(
            shown ?? "a.jpg: this photo couldn't be added. Try again.",
            await PageActions.ShownAfterAsync(panel, "UploadOneAsync", [captures, new WallCapturePipelineOptions()], file));
        Assert.Equal(
            shown ?? "The video could not be removed. Try again.",
            await PageActions.ShownAfterAsync(new WallCaptureVideoUpload(), "RemoveAsync", [captures]));
    }

    [Fact]
    public async Task AnUploadTheBrowserStopped_IsSaid_WithoutTheScriptsError()
    {
        object[] services = [captures, new WallCapturePipelineOptions(), new ThrowingJsRuntime(new JSException("TypeError: x is undefined"))];

        Assert.Equal(
            "The video could not be uploaded. Try again.",
            await PageActions.ShownAfterAsync(new WallCaptureVideoUpload(), "UploadAsync", services, new ChangeEventArgs()));

        var zone = new RefreshDropZone { EnsureRefreshAsync = () => Task.FromResult<WallRefreshView?>(Run with { Photos = [], Videos = [] }) };
        await PageActions.RunAsync(zone, "UploadAsync", services);
        var problems = (List<RefreshFile>)typeof(RefreshDropZone).GetField("problems", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(zone)!;
        Assert.Equal("The upload stopped. Try again.", Assert.Single(problems).Problem);
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task TheWallUpdatesChecks_SayWhatFailed(Exception error, string? shown)
    {
        var refreshes = Substitute.For<IWallRefreshService>();
        refreshes.DecideCheckAsync(default, default, default).ThrowsAsyncForAnyArgs(error);
        var reviews = Substitute.For<IUpdateReviewService>();
        reviews.GetAsync(default).ThrowsAsyncForAnyArgs(error);

        Assert.Equal(
            shown ?? "The answer could not be saved. Try again.",
            await PageActions.ShownAfterAsync(
                new RefreshConfirm { View = Run }, "AnswerAsync", [refreshes], new RefreshCheckAnswer(Guid.NewGuid(), UpdateExceptionAnswer.Undo)));
        Assert.Equal(
            shown ?? "The update could not be loaded. Reload the page and try again.",
            await PageActions.ShownAfterAsync(new UpdateReviewScreen { View = Run }, "ReloadAsync", [reviews]));
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task AHoldsProduct_SaysWhatFailed(Exception error, string? shown)
    {
        var products = Substitute.For<IHoldProductService>();
        products.EnsureAsync(default, default!, default!).ThrowsAsyncForAnyArgs(error);
        Func<Task<HoldProductView>> change = () => Task.FromException<HoldProductView>(error);
        var picker = new HoldProductPicker();

        Assert.Equal(
            shown ?? "The product could not be saved. Try again.",
            await PageActions.ShownAfterAsync(new HoldProductDetails(), "RunAsync", [products], change));
        await PageActions.RunAsync(picker, "ApplyAsync", [products]);
        var session = (HoldProductPickerSession)typeof(HoldProductPicker).GetField("session", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(picker)!;
        Assert.Equal(shown ?? "The product could not be added. Try again.", session.Error);
    }

    [Fact]
    public async Task AMarkerNumberOutOfRange_IsSaid_WithTheLimits()
    {
        var glyphs = Substitute.For<IWallGlyphService>();
        glyphs.GetGlyphSettingsAsync(default).ReturnsForAnyArgs(new WallGlyphSettings(false, null));
        Func<Task> failing = () => Task.FromException(new ArgumentOutOfRangeException("markerSizeMm"));

        Assert.Equal(
            "A marker size is between 0 and 1000 mm, a marker segment between 0 and 999.",
            await PageActions.ShownAfterAsync(new WallMarkerSettings(), "RunAsync", [glyphs, NoSegments()], failing));
    }

    // The marker settings read the list again before they say what failed.
    private static IWallSegmentService NoSegments()
    {
        var segments = Substitute.For<IWallSegmentService>();
        segments.GetSegmentsAsync(default).ReturnsForAnyArgs(new List<WallSegment>());
        return segments;
    }
}
