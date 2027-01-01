// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <content>What the buttons of the page do.</content>
public partial class BoulderDetail
{
    // A reported boulder drops out of the reporter's view: back to the list, the report is with the admins.
    private void LeaveReportedBoulder() => Navigation.NavigateTo($"/walls/{WallId}?view=boulders");

    /// <summary>
    /// Switches the view between today's wall and the historic one. Explicit state rather than a
    /// flip, so the two toggle buttons each say where they GO and pressing the active one is a no-op
    /// reload rather than a surprise switch.
    /// </summary>
    private async Task ShowGenerationAsync(bool historic)
    {
        ShownHolds.ShowHistoric = historic;
        _show3D &= !historic;

        // All three have to move together: the holds are re-resolved onto the generation being shown,
        // LoadWallHolds swaps the schematic hold data, and the photos underneath come from the panel
        // rows — without re-fetching them "Then" would show old holds on today's images.
        await ShownHolds.ResolveRenderHoldsAsync();
        await ShownHolds.LoadWallHoldsAsync();
        await PanelView.LoadAsync();
    }

    /// <summary>The header's photo / 3D button. The 3D model is today's wall, so 3D asked for on "Then" goes to "Now" first.</summary>
    private async Task SetShow3DAsync(bool show)
    {
        if (show && ShownHolds.ShowHistoric)
        {
            await ShowGenerationAsync(historic: false);
        }

        _show3D = show;
    }

    private async Task PublishDraft()
    {
        try
        {
            await BoulderService.PublishBoulderAsync(BoulderId);
            await LoadBoulder();
        }
        catch (Exception ex)
        {
            _publishError = ActionErrorText.Describe(ex, Logger, "Could not publish the boulder", WallId);
        }
    }

    // Logging an attempt, rating, favouriting and commenting are NOT handled here any more.
    // They are written by the delegated DOM handler in wwwroot/js/offline-actions.js, which
    // keeps them working with the circuit down and — being the only writer — makes a
    // double-application impossible. The page catches up via OnOfflineQueueFlushed.
    //
    // Everything below still needs a live circuit (delete, archive). Each
    // runs through Guard so a throw can never strand a flag or vanish silently.

    /// <summary>
    /// Runs a server round-trip, always re-rendering afterwards and always telling the user when
    /// it failed. The pattern this replaces set an "in flight" flag, awaited, then cleared the
    /// flag on the happy path only: a throw (or a circuit dropping mid-await) left the buttons
    /// disabled forever with no message, which is exactly the "cannot log ascents" symptom.
    /// Any busy flag added later belongs in the <c>finally</c>, never after the <c>await</c>.
    /// </summary>
    private async Task Guard(Func<Task> action, string failureLabel)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            await ShowToast(ActionErrorText.Describe(ex, Logger, failureLabel, WallId));
        }
        finally
        {
            StateHasChanged();
        }
    }

    // A backdated log runs the server path directly (not the offline queue), so it needs a live
    // circuit — acceptable for a deliberate "log an old ascent" action. The picked wall-clock time
    // is stored verbatim (offset zero) to preserve the chosen climb date.
    private Task LogBackdated(AttemptType type) => Guard(async () =>
    {
        await PickedClimb.LogAsync(AttemptService, BoulderId, type, _backdateTime, _backdate?.Laps);
        await LoadBoulder();
        if (_activityFeed != null)
        {
            await _activityFeed.ReloadAsync();
        }

        await ShowToast($"Logged {type} at {_backdateTime:MMM d, HH:mm}");
    }, "Could not log that attempt");

    private Task DeleteAttempt(Guid attemptId) => Guard(async () =>
    {
        try
        {
            await AttemptService.DeleteAttemptAsync(attemptId);
            await LoadBoulder();
        }
        finally
        {
            // Also when it was already gone (deleted elsewhere): the row must leave the list. Stays on the page it is on.
            if (_activityFeed != null)
            {
                await _activityFeed.RefreshAsync();
            }
        }
    }, "Could not delete that attempt");

    private Task ClearRating() => Guard(async () =>
    {
        await FeedbackService.RemoveRatingAsync(BoulderId);
        _rating = await FeedbackService.GetRatingAsync(BoulderId);
    }, "Could not clear your rating");

    private Task ArchiveBoulder() => Guard(async () =>
    {
        await BoulderService.ArchiveBoulderAsync(BoulderId);
        await LoadBoulder();
        await ShowToast("Boulder archived");
    }, "Archive failed");

    private Task ConfirmReview() => Guard(async () =>
    {
        await BoulderService.ConfirmReviewAsync(BoulderId);
        await LoadBoulder();
        await ShowToast("Boulder signed off");
    }, "Could not sign off the boulder");

    private Task UnarchiveBoulder() => Guard(async () =>
    {
        await BoulderService.UnarchiveBoulderAsync(BoulderId);
        await LoadBoulder();
        await ShowToast("Boulder restored");
    }, "Restore failed");

    // The grade at the top follows the decision; the wall's cached copy of the boulder is renewed by the feed.
    private void ShowDecidedGrade(GradeVoteBlock now)
    {
        if (_boulder is null)
        {
            return;
        }

        if (now.Lap == 1)
        {
            _boulder.Grade = now.SetGrade;
        }
        else if (_boulder.LapGrades is { } laps && now is { SetGrade: { } grade } && now.Lap - 2 < laps.Count)
        {
            _boulder.LapGrades = [.. laps.Take(now.Lap - 2), grade, .. laps.Skip(now.Lap - 1)];
        }
    }

    /// <summary>
    /// An upload writes an activity entry, so the feed below the strip is stale until it re-reads.
    /// The strip refreshes itself.
    /// </summary>
    private async Task OnBetaVideoUploaded()
    {
        if (_activityFeed != null)
        {
            await _activityFeed.ReloadAsync();
        }
    }

    private async Task ShowToast(string message)
    {
        _toast = message;
        StateHasChanged();
        await Task.Delay(2000);
        _toast = null;
        StateHasChanged();
    }
}
