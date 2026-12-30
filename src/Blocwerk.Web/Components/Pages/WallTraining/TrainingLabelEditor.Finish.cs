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
    private readonly TrainingFinishDraft answers = new();
    private IReadOnlyList<string> warnings = [];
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

    private async Task OpenFinishAsync()
    {
        message = FinishBlocked;
        (finishing, sendError, warnings) = (message is null, null, []);
        if (!finishing)
        {
            return;
        }

        try
        {
            // What to know when not every hold has an outline; the sheet leaves out what the answer "yes" settles.
            // That the photo does not fit is said now, not after the questions; they can still send once there is room.
            var check = await Bundles.CheckAsync(ProjectId, wholeImageChecked: false);
            (warnings, sendError) = (check?.Warnings ?? [], check?.NoRoom);
        }
        catch (Exception ex) when (ex is TrainingRefusedException or UnauthorizedAccessException)
        {
            sendError = ex.Message;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning(ex, "Checking training project {ProjectId} before sending failed.", ProjectId);
            sendError = "The photo could not be checked. Reload the page and try again.";
        }
    }

    /// <summary>The labels changed on another page: they are shown first, and "every hold" is asked again.</summary>
    private async Task LookAgainAsync()
    {
        (finishing, sendError) = (false, null);
        await ReloadAsync();
        message = "These are the newest labels. Look at them, then finish the photo.";
    }

    private async Task MarkPeopleAsync()
    {
        finishing = false;
        await ShowAreasAsync(true);
        message ??= "Choose \"Ignore\" and \"a person\", then drag over each person and save the areas.";
    }

    private async Task SendAsync(TrainingFinishAnswers given)
    {
        if (sending || draft is null)
        {
            return;
        }

        sending = true;
        await writes.WaitAsync();
        try
        {
            sendError = await TrySendAsync(given);
        }
        catch (Exception ex) when (ex is TrainingRefusedException or UnauthorizedAccessException)
        {
            sendError = ex.Message;
            stale = stale || (ex is TrainingRefusedException && await SavedElsewhereAsync());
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

    // Asked after a refusal, whose reason is on the sheet already: when this cannot be read, that reason has to do.
    private async Task<bool> SavedElsewhereAsync()
    {
        try
        {
            return await Drafts.GetAsync(ProjectId) is { } saved && saved.Stamp != draft?.Stamp;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogWarning(ex, "Reading training project {ProjectId} after a refusal failed.", ProjectId);
            return false;
        }
    }

    /// <summary>Why it was not sent, or null.</summary>
    private async Task<string?> TrySendAsync(TrainingFinishAnswers given)
    {
        if (!await Projects.SaveRightsAsync(ProjectId, given.Rights))
        {
            return TrainingSaveFeedback.GoneMessage;
        }

        var labels = draft!.Labels;
        if (labels.WholeImageChecked != given.EveryHold)
        {
            var saved = await TrySaveAsync(stamp => Drafts.SaveAreasAsync(ProjectId, stamp, labels.Areas, given.EveryHold));
            if (!saved.Accepted)
            {
                return saved.Message;
            }
        }

        await Bundles.ConfirmAsync(ProjectId, draft.Stamp);
        return null;
    }
}
