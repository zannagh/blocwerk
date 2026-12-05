// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.State;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>What the editor's pre-deploy save reports from what it still holds after its save.</summary>
public sealed class WallPhotoEditorFlushTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public void APendingDeletion_IsNotSavedInTheEverythingScope_AndKeptInTheAddsAndMovesScope()
    {
        var editor = new WallPhotoEditor();
        Pending<HashSet<Guid>>(editor, "_deletedHoldIds").Add(Guid.NewGuid());

        Assert.Equal(EditFlushOutcome.NotSaved, Outcome(editor, WallFlushScope.Everything));
        Assert.Equal(EditFlushOutcome.SavedOnServer, Outcome(editor, WallFlushScope.AddsAndMovesOnly));
    }

    [Fact]
    public void APendingMark_CountsLikeADeletion()
    {
        var editor = new WallPhotoEditor();
        Pending<HashSet<Guid>>(editor, "_markChangedHoldIds").Add(Guid.NewGuid());

        Assert.Equal(EditFlushOutcome.NotSaved, Outcome(editor, WallFlushScope.Everything));
        Assert.Equal(EditFlushOutcome.SavedOnServer, Outcome(editor, WallFlushScope.AddsAndMovesOnly));
    }

    [Theory]
    [InlineData("_updatedHoldIds")]
    [InlineData("_alignmentChangedIds")]
    public void APendingMove_IsNotSavedInEitherScope(string field)
    {
        var editor = new WallPhotoEditor();
        Pending<HashSet<Guid>>(editor, field).Add(Guid.NewGuid());

        Assert.Equal(EditFlushOutcome.NotSaved, Outcome(editor, WallFlushScope.AddsAndMovesOnly));
        Assert.Equal(EditFlushOutcome.NotSaved, Outcome(editor, WallFlushScope.Everything));
    }

    [Fact]
    public void APendingAdd_IsNotSavedInEitherScope_AndNothingPendingIsSaved()
    {
        var editor = new WallPhotoEditor();
        Assert.Equal(EditFlushOutcome.SavedOnServer, Outcome(editor, WallFlushScope.Everything));

        Pending<List<Hold>>(editor, "_addedHolds").Add(new Hold());

        Assert.Equal(EditFlushOutcome.NotSaved, Outcome(editor, WallFlushScope.AddsAndMovesOnly));
    }

    private static T Pending<T>(WallPhotoEditor editor, string field) =>
        (T)typeof(WallPhotoEditor).GetField(field, Private)!.GetValue(editor)!;

    private static EditFlushOutcome Outcome(WallPhotoEditor editor, WallFlushScope scope) =>
        (EditFlushOutcome)typeof(WallPhotoEditor).GetMethod("OutcomeAfterFlushSave", Private)!.Invoke(editor, [scope])!;
}
