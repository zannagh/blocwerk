// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.WallTraining;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.WallTraining;

/// <content>
/// "Right": a hold that needs no change is checked with one press. It is saved at once and apart from the editor's changes,
/// which stay as they are.
/// </content>
public partial class TrainingLabelEditor
{
    /// <summary>One write of this page at a time: a second one would carry a stamp the first has just used up.</summary>
    private readonly SemaphoreSlim writes = new(1, 1);

    /// <summary>
    /// After an answer the next hold stands where the last one was: for this long another press is the rest of a double tap or
    /// a key held down, not an answer about a hold somebody has seen.
    /// </summary>
    private static readonly TimeSpan Settling = TimeSpan.FromMilliseconds(500);

    private bool answering;
    private long? answeredAt;

    /// <summary>The clock; the tests have their own.</summary>
    [Parameter]
    public TimeProvider Clock { get; set; } = TimeProvider.System;

    private RenderFragment? QuestionAbout(Hold hold)
    {
        var said = SaidRight(hold.Id);
        if (draft?.Editable != true || (!said && !IsUnchecked(hold.Id)))
        {
            return null;
        }

        var unsaved = editor?.HasUnsavedEditOf(hold.Id) == true;
        return builder =>
        {
            builder.OpenComponent<TrainingRightQuestion>(0);
            builder.AddComponentParameter(1, nameof(TrainingRightQuestion.SaidRight), said);
            builder.AddComponentParameter(2, nameof(TrainingRightQuestion.Unsaved), unsaved);
            builder.AddComponentParameter(3, nameof(TrainingRightQuestion.HoldId), hold.Id);
            builder.AddComponentParameter(4, nameof(TrainingRightQuestion.OnAnswer), EventCallback.Factory.Create<(Guid Hold, bool Right)>(this, a => SayRightAsync(a.Hold, a.Right)));
            builder.CloseComponent();
        };
    }

    private bool IsUnchecked(Guid holdId) => draft?.Unchecked?.Contains(holdId) == true;

    private bool SaidRight(Guid holdId) => draft?.Labels.Holds.Any(h => h.Id == holdId && h.Vouched == true) == true;

    /// <summary>The page's own button: the hold it was shown for is right, and the next one comes.</summary>
    private async Task RightAndNextAsync(Guid holdId)
    {
        if (await SayRightAsync(holdId, true) && focus.Hold is null)
        {
            Step(1);
        }
    }

    /// <summary>Saves the answer about the hold that was shown when the button was pressed; whether it was taken.</summary>
    private async Task<bool> SayRightAsync(Guid holdId, bool right)
    {
        if (answering || (answeredAt is { } last && Clock.GetElapsedTime(last) < Settling))
        {
            answeredAt = Clock.GetTimestamp();      // a key held down goes on being one press
            return false;
        }

        // An edit that is not saved is on the photo, but not in the labels: "Right" would be about the outline before it.
        if (editor?.HasUnsavedEditOf(holdId) == true)
        {
            message = "Save your change to this hold first. It counts as checked then.";
            return false;
        }

        answering = true;
        await writes.WaitAsync();
        try
        {
            return draft is not null && SaidRight(holdId) != right
                && (await TrySaveAsync(stamp => Drafts.SayRightAsync(ProjectId, stamp, holdId, right))).Accepted;
        }
        finally
        {
            writes.Release();
            (answering, answeredAt) = (false, Clock.GetTimestamp());
        }
    }

    /// <summary>One save of the labels: what came of it is on the page, and the list of holds not checked yet is new.</summary>
    private async Task<TrainingSaveFeedback> TrySaveAsync(Func<int, Task<TrainingSaveResult>> save)
    {
        var from = draft!.Stamp;
        TrainingSaveFeedback feedback;
        try
        {
            feedback = TrainingSaveFeedback.From(await save(from), from);
        }
        catch (Exception ex) when (ex is TrainingRefusedException or UnauthorizedAccessException)
        {
            feedback = TrainingSaveFeedback.Refused(ex.Message, from);
        }

        (stale, refused) = (feedback.Stale, !feedback.Accepted);
        message = feedback.Message;
        draft = draft with { Stamp = feedback.Stamp };
        MergeSplit.PageStamp = feedback.Stamp;
        if (feedback.Accepted)
        {
            await RefreshUncheckedAsync(feedback.Stamp);
        }

        return feedback;
    }
}
