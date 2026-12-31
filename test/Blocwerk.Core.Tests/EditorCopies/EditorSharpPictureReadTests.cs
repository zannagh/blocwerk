// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services.ScanView;
using Blocwerk.Web.Components.Shared;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using static Blocwerk.Core.Tests.EditorCopies.EditorSharpPictureTests;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>When the editor reads the wall's scan, and whose tiles it shows: only those of the photo it draws.</summary>
public sealed class EditorSharpPictureReadTests
{
    private static readonly ScanViewDocument BothPanels = EditorScans.Document(
        (EditorWall.Panel, "a", EditorScans.Shown), (EditorWall.NextPanel, "b", EditorScans.NextShown));

    private Dictionary<string, object?> parameters = [];

    [Fact]
    public async Task TilesOfAnotherPhotoOfThePanel_StayAway()
    {
        var scans = Substitute.For<IScanViewService>();
        scans.GetAsync(default).ReturnsForAnyArgs(EditorScans.Document((EditorWall.Panel, "a", "cropped by somebody else")));

        await using var copy = await OpenAsync(scans);

        Assert.Null(Layer(copy));
        await scans.Received(1).GetAsync(EditorWall.WallId);
    }

    [Fact]
    public async Task SteppingThroughThePanels_ReadsTheWallOnce()
    {
        var scans = Substitute.For<IScanViewService>();
        scans.GetAsync(default).ReturnsForAnyArgs(BothPanels);
        await using var copy = await OpenAsync(scans);

        await StepAsync(copy, EditorWall.NextPanel, EditorScans.NextShown);
        Assert.Contains("\"photoSha\":\"b\"", Layer(copy)!["data-bw-scan"], StringComparison.Ordinal);
        await StepAsync(copy, EditorWall.Panel, EditorScans.Shown);

        await scans.Received(1).GetAsync(EditorWall.WallId);
    }

    [Fact]
    public async Task ACroppedPhoto_HasTheWallReadAgain()
    {
        var scans = Substitute.For<IScanViewService>();
        scans.GetAsync(default).ReturnsForAnyArgs(
            EditorScans.Document((EditorWall.Panel, "a", EditorScans.Shown)),
            EditorScans.Document((EditorWall.Panel, "a", "cropped")));
        await using var copy = await OpenAsync(scans);

        await StepAsync(copy, EditorWall.Panel, "cropped");

        Assert.NotNull(Layer(copy));
        await scans.Received(2).GetAsync(EditorWall.WallId);
    }

    [Fact]
    public async Task APanelSwitchedWhileTheReadRuns_GetsItsOwnTiles()
    {
        var (scans, answer) = Waiting();
        await using var copy = await OpenAsync(scans);

        await StepAsync(copy, EditorWall.NextPanel, EditorScans.NextShown);
        Assert.Null(Layer(copy));
        answer.SetResult(BothPanels);
        await copy.LookAsync("read");

        Assert.Contains("\"photoSha\":\"b\"", Layer(copy)!["data-bw-scan"], StringComparison.Ordinal);
        await scans.Received(1).GetAsync(EditorWall.WallId);
    }

    [Fact]
    public async Task AnEditorClosedWhileTheReadRuns_DoesNothingWithTheAnswer()
    {
        var (scans, answer) = Waiting();
        await using var copy = await OpenAsync(scans);

        await copy.CloseAsync();
        answer.SetResult(BothPanels);
        await Task.Yield();

        Assert.DoesNotContain("bwScanZoom", copy.Written, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFailedRead_IsTriedAgainAtTheNextPanel_NotAtEveryDraw()
    {
        var scans = Substitute.For<IScanViewService>();
        scans.GetAsync(default).ReturnsForAnyArgs(_ => throw new InvalidOperationException("database"), _ => BothPanels);
        await using var copy = await OpenAsync(scans);
        await StepAsync(copy, EditorWall.Panel, EditorScans.Shown);
        await scans.Received(1).GetAsync(EditorWall.WallId);

        await StepAsync(copy, EditorWall.NextPanel, EditorScans.NextShown);

        Assert.NotNull(Layer(copy));
        await scans.Received(2).GetAsync(EditorWall.WallId);
    }

    [Fact]
    public async Task ARefusedUser_HasTheEditor_WithoutLayerOrSwitch()
    {
        var scans = Substitute.For<IScanViewService>();
        scans.GetAsync(default).ThrowsAsyncForAnyArgs(new UnauthorizedAccessException());

        await using var copy = await OpenAsync(scans);
        await copy.PressAsync("Layers and highlights");

        Assert.Contains("class=\"wall-photo\"", copy.Page.Html, StringComparison.Ordinal);
        Assert.Null(Layer(copy));
        Assert.Null(SwitchBox(copy));
        await scans.Received(1).GetAsync(EditorWall.WallId);
    }

    private static (IScanViewService Scans, TaskCompletionSource<ScanViewDocument?> Answer) Waiting()
    {
        var scans = Substitute.For<IScanViewService>();
        var answer = new TaskCompletionSource<ScanViewDocument?>();
        scans.GetAsync(default).ReturnsForAnyArgs(answer.Task);
        return (scans, answer);
    }

    private Task<PageCopy> OpenAsync(IScanViewService scans) =>
        PageCopy.OpenAsync<WallPhotoEditor>(
            page => parameters = EditorPlaces.Panel(page, EditorWall.Panel, EditorWall.Holds()), With(scans));

    private Task StepAsync(PageCopy copy, Guid panel, string sha)
    {
        parameters[nameof(WallPhotoEditor.ScanPanelId)] = panel;
        parameters[nameof(WallPhotoEditor.ScanPhotoSha)] = sha;
        return copy.GiveAsync($"step to {sha}", parameters);
    }
}
