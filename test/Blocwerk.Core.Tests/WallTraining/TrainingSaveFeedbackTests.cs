// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining;
using Blocwerk.Web.Components.Pages.WallTraining;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.State;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>What the labelling page does with a save's answer: only a real save lets the editor forget the batch.</summary>
public sealed class TrainingSaveFeedbackTests
{
    [Fact]
    public void ASavedBatch_IsAccepted_WithTheNewStamp()
    {
        Assert.Equal(new TrainingSaveFeedback(true, 6, false, null), TrainingSaveFeedback.From(new(TrainingSaveOutcome.Saved, 6), 5));
    }

    [Fact]
    public void AStaleSave_IsNotAccepted_AndKeepsThePagesStamp()
    {
        var feedback = TrainingSaveFeedback.From(new(TrainingSaveOutcome.Stale, 9), 5);

        Assert.False(feedback.Accepted);
        Assert.True(feedback.Stale);
        Assert.Equal(5, feedback.Stamp);
    }

    [Fact]
    public void AGoneOrRefusedSave_IsNotAccepted()
    {
        Assert.False(TrainingSaveFeedback.From(new(TrainingSaveOutcome.NotFound, 5), 5).Accepted);
        Assert.False(TrainingSaveFeedback.Refused("bad shape", 5).Accepted);
    }

    [Fact]
    public void ARefusedDeleteOnlyBatch_IsNotSaved()
    {
        // The host refused the batch, so the one deletion is still pending after the flush.
        Assert.Equal(EditFlushOutcome.NotSaved, EditorFlushPolicy.WallEditorAfterSave(0, 0, 0, 1, 0, WallFlushScope.Everything));
        Assert.Equal(EditFlushOutcome.SavedOnServer, EditorFlushPolicy.WallEditorAfterSave(0, 0, 0, 0, 0, WallFlushScope.Everything));

        // Kept back on purpose in the adds-and-moves scope: the wall page keeps them on the device.
        Assert.Equal(EditFlushOutcome.SavedOnServer, EditorFlushPolicy.WallEditorAfterSave(0, 0, 0, 1, 1, WallFlushScope.AddsAndMovesOnly));
    }

    [Fact]
    public void DeletionsHandedBackToKeep_AreNotSavedOnTheTrainingPage()
    {
        var kept = new WallFlushResult(EditFlushOutcome.SavedOnServer, [Guid.NewGuid()], [], [], []);

        Assert.Equal(EditFlushOutcome.NotSaved, TrainingSaveFeedback.FlushOutcome(kept));
        Assert.Equal(EditFlushOutcome.SavedOnServer, TrainingSaveFeedback.FlushOutcome(kept with { KeepDeleted = [] }));
    }
}
