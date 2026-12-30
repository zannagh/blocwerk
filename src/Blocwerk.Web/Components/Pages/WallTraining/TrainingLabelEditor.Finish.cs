// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Web.Components.Pages.WallTraining;

/// <content>
/// Finish: saves where the photo is from and whether every hold has an outline, then confirms the labels as the next version.
/// Each step is safe to repeat, so a send that stops halfway is simply sent again.
/// </content>
public partial class TrainingLabelEditor
{
    private bool finishing;
    private bool sending;
    private string? sendError;

    /// <summary>What was said about the photo's source before.</summary>
    [Parameter]
    public TrainingRights Rights { get; set; } = new(TrainingSource.NotStated, null, null, null, null, false);

    [Inject]
    private ITrainingBundleService Bundles { get; set; } = default!;

    [Inject]
    private ITrainingProjectService Projects { get; set; } = default!;

    [Inject]
    private ILogger<TrainingLabelEditor> Logger { get; set; } = default!;

    private void OpenFinish()
    {
        message = FinishBlocked;
        (finishing, sendError) = (message is null, null);
    }

    private async Task MarkPeopleAsync()
    {
        finishing = false;
        await ShowAreasAsync(true);
        message ??= "Choose \"Ignore\" and \"a person\", then drag over each person and save the areas.";
    }

    private async Task SendAsync(TrainingFinishAnswers answers)
    {
        if (sending || draft is null)
        {
            return;
        }

        sending = true;
        await writes.WaitAsync();
        try
        {
            sendError = await TrySendAsync(answers);
        }
        catch (Exception ex) when (ex is TrainingRefusedException or UnauthorizedAccessException)
        {
            sendError = ex.Message;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Another page confirmed or withdrew at the same moment, or the photo could not be read: say so, keep the page.
            Logger.LogWarning(ex, "Confirming training project {ProjectId} failed.", ProjectId);
            sendError = "Sending did not work. Reload the page and try again.";
        }
        finally
        {
            sending = false;
            writes.Release();
        }

        if (sendError is null)
        {
            finishing = false;
            await OnConfirmed.InvokeAsync();
        }
    }

    /// <summary>Why it was not sent, or null.</summary>
    private async Task<string?> TrySendAsync(TrainingFinishAnswers answers)
    {
        if (!await Projects.SaveRightsAsync(ProjectId, answers.Rights))
        {
            return TrainingSaveFeedback.GoneMessage;
        }

        var labels = draft!.Labels;
        if (labels.WholeImageChecked != answers.EveryHold)
        {
            var saved = await TrySaveAsync(stamp => Drafts.SaveAreasAsync(ProjectId, stamp, labels.Areas, answers.EveryHold));
            if (!saved.Accepted)
            {
                return saved.Message;
            }
        }

        await Bundles.ConfirmAsync(ProjectId, draft.Stamp);
        return null;
    }
}
