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

    private RenderFragment? QuestionAbout(Hold hold)
    {
        var said = SaidRight(hold.Id);
        if (draft?.Editable != true || (!said && !IsUnchecked(hold.Id)))
        {
            return null;
        }

        return builder =>
        {
            builder.OpenComponent<TrainingRightQuestion>(0);
            builder.AddComponentParameter(1, nameof(TrainingRightQuestion.SaidRight), said);
            builder.AddComponentParameter(2, nameof(TrainingRightQuestion.OnAnswer), EventCallback.Factory.Create<bool>(this, right => SayRightAsync(hold.Id, right)));
            builder.CloseComponent();
        };
    }

    private bool IsUnchecked(Guid holdId) => draft?.Unchecked?.Contains(holdId) == true;

    private bool SaidRight(Guid holdId) => draft?.Labels.Holds.Any(h => h.Id == holdId && h.Vouched == true) == true;

    /// <summary>The page's own button: the hold it looks at is right, and the next one comes.</summary>
    private async Task RightAndNextAsync()
    {
        if (focus.Hold is { } hold && await SayRightAsync(hold, true))
        {
            Step(1);
        }
    }

    private async Task<bool> SayRightAsync(Guid holdId, bool right)
    {
        await writes.WaitAsync();
        try
        {
            if (draft is null || SaidRight(holdId) == right)
            {
                return false;       // a second press before the first was answered
            }

            return (await TrySaveAsync(stamp => Drafts.SayRightAsync(ProjectId, stamp, holdId, right))).Accepted;
        }
        finally
        {
            writes.Release();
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
