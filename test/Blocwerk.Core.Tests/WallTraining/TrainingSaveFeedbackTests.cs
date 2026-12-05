// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining;
using Blocwerk.Web.Components.Pages.WallTraining;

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
}
