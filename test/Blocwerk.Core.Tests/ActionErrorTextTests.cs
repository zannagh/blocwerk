// <copyright file="ActionErrorTextTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace Blocwerk.Core.Tests;

/// <summary>A failed action on a page: a refusal is shown as written, anything else is logged and stays internal.</summary>
public class ActionErrorTextTests
{
    private static readonly Guid WallId = Guid.NewGuid();

    private readonly ILogger logger = Substitute.For<ILogger>();

    [Fact]
    public void ARefusalWrittenForThePerson_IsShown_AndNotLogged()
    {
        Assert.Equal("Publish failed: Select a hold", Describe(new UserFacingException("Select a hold")));
        Assert.Equal("Publish failed: Not from a kiosk", Describe(new KioskRestrictedException("Not from a kiosk")));
        Assert.Equal($"Publish failed: {GuestReadOnlyException.Refusal}", Describe(new GuestReadOnlyException()));
        Assert.Equal($"Publish failed: {AnonymousWriteException.Refusal}", Describe(new AnonymousWriteException()));
        Assert.Equal(
            $"Publish failed: {ImageRecognitionUnavailableException.QueueMessage}",
            Describe(new ImageRecognitionUnavailableException(ImageRecognitionUnavailableException.QueueMessage)));
        Assert.Equal($"Publish failed: {TermsNotAcceptedException.Refusal}", Describe(new TermsNotAcceptedException()));
        Assert.Equal("Publish failed: Sign in", Describe(new KioskSettingRefusedException("Sign in")));
        Assert.Empty(logger.ReceivedCalls());
    }

    [Theory]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(TimeoutException))]
    public void AnUnexpectedError_IsLogged_AndItsTextStaysInternal(Type type)
    {
        var error = (Exception)Activator.CreateInstance(type, "relation \"Holds\" does not exist")!;

        Assert.Equal("Publish failed. Reload the page and try again.", Describe(error));
        AssertLogged(error);
    }

    [Fact]
    public void AMissingRight_IsSaid_WithoutTheIdsOfTheGuard()
    {
        var error = new UnauthorizedAccessException($"User {Guid.NewGuid()} is not an admin of wall {WallId}.");

        var text = Describe(error);

        Assert.StartsWith("Publish failed: you are not allowed", text);
        Assert.DoesNotContain(WallId.ToString(), text);
        AssertLogged(error);
    }

    [Fact]
    public void TheWallPage_PutsNoRawErrorIntoAMessage()
    {
        var pages = Path.Combine(RepoRoot(), "src", "Blocwerk.Web", "Components", "Pages", "Walls");
        var parts = Directory.GetFiles(Path.Combine(pages, "WallPage"));
        var files = Directory.GetFiles(pages, "WallDetail*").Concat(parts).Where(f => f.EndsWith(".razor") || f.EndsWith(".cs")).ToList();

        Assert.NotEmpty(parts);
        Assert.NotEmpty(files);
        Assert.All(files, f => Assert.DoesNotContain("{ex.Message}", File.ReadAllText(f)));
    }

    [Theory]
    [InlineData("WallPanelGrid.razor")]
    [InlineData("PanelLinkTool.razor.cs")]
    [InlineData("BoulderBetaVideos.razor")]
    [InlineData("BoulderComments.razor")]
    [InlineData("BigWallUpdateUploader.razor")]
    [InlineData("BigWallUpdate.Promote.cs")]
    [InlineData("BigWallUpdate.Session.cs")]
    [InlineData("BigWallUpdate.Shapes.cs")]
    [InlineData("BigWallUpdate.razor.cs")]
    [InlineData("CarryoverReview.Relocations.cs")]
    [InlineData("CarryoverReview.Reviewed.cs")]
    [InlineData("ShapeRecognitionStep.razor.cs")]
    [InlineData("ShapeReviewStep.razor.cs")]
    [InlineData("WallPhotoEditor.razor")]
    [InlineData("WallPhotoEditor.BatchChanges.cs")]
    [InlineData("WallPhotoEditor.Border.cs")]
    [InlineData("WallPhotoEditor.Drawing.cs")]
    [InlineData("WallPhotoEditor.Escape.cs")]
    [InlineData("WallPhotoEditor.HoldClick.cs")]
    [InlineData("WallPhotoEditor.Keys.cs")]
    [InlineData("WallPhotoEditor.LifeCycle.cs")]
    [InlineData("WallPhotoEditor.Marks.cs")]
    [InlineData("WallPhotoEditor.NewFace.cs")]
    [InlineData("WallPhotoEditor.Parameters.cs")]
    [InlineData("WallPhotoEditor.Pointer.cs")]
    [InlineData("WallPhotoEditor.SelectedHold.cs")]
    [InlineData("WallPhotoEditor.ShapePoints.cs")]
    [InlineData("WallPhotoEditor.ShapeTilt.cs")]
    [InlineData("WallPhotoEditor.Stamp.cs")]
    [InlineData("WallPhotoEditor.State.cs")]
    [InlineData("WallPhotoEditor.ToolState.cs")]
    [InlineData("WallPhotoEditor.Toolbar.cs")]
    [InlineData("WallPhotoEditor.Usage.cs")]
    [InlineData("WallPhotoEditor.ViewPreference.cs")]
    [InlineData("WallPhotoEditor.VirtualHolds.cs")]
    [InlineData("../Pages/Join.razor")]
    [InlineData("../Pages/Walls/WallGalleryPanel.razor")]
    [InlineData("../Pages/Walls/WallGalleryPanel.Feed.cs")]
    [InlineData("../Pages/Walls/WallKioskAnonymousPanel.razor")]
    [InlineData("../Pages/Walls/WallList.razor")]
    [InlineData("../Pages/Walls/BoulderCreate.razor")]
    [InlineData("../Pages/Walls/BoulderRevise.razor")]
    public void Screens_ShowNoRawError(string file) =>
        Assert.DoesNotContain(
            "ex.Message",
            File.ReadAllText(Path.Combine(RepoRoot(), "src", "Blocwerk.Web", "Components", "Shared", file)));

    // A decision that could not be saved is only in the page there: a reload would lose it without a word.
    [Theory]
    [InlineData("BigWallUpdate.razor.cs", 4)]
    [InlineData("BigWallUpdate.Promote.cs", 1)]
    [InlineData("CarryoverReview.Relocations.cs", 2)]
    [InlineData("CarryoverReview.Reviewed.cs", 1)]
    [InlineData("../Pages/Walls/BoulderCreate.razor", 1)]
    [InlineData("../Pages/Walls/BoulderRevise.razor", 1)]
    public void WhereUnsavedDecisionsAreInThePage_NoErrorAdvisesAReload(string file, int places)
    {
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Blocwerk.Web", "Components", "Shared", file));

        Assert.Equal(places, Regex.Count(source, @"ActionErrorText\.Describe\("));
        Assert.Equal(places, Regex.Count(source, @"ActionErrorText\.Describe\([^;]*WallId,\s*(ActionErrorText\.TryAgain|"")"));
    }

    [Fact]
    public void TheAdvice_FollowsAnUnexpectedError_ButNoRefusal()
    {
        Assert.Equal("Save failed. Try again.", ActionErrorText.Describe(new TimeoutException("x"), logger, "Save failed", WallId, ActionErrorText.TryAgain));
        Assert.Equal("Save failed: No", ActionErrorText.Describe(new UserFacingException("No"), logger, "Save failed", WallId, ActionErrorText.TryAgain));
    }

    private static string RepoRoot([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", ".."));

    private string Describe(Exception ex) => ActionErrorText.Describe(ex, logger, "Publish failed", WallId);

    private void AssertLogged(Exception error) =>
        Assert.Contains(logger.ReceivedCalls(), c => c.GetMethodInfo().Name == nameof(ILogger.Log) && c.GetArguments().Contains(error));
}
