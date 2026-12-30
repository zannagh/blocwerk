// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.WallTraining;

public partial class TrainingLabelEditor
{
    private static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(2);

    private readonly List<ShapePoint> noBorder = [];
    private readonly CancellationTokenSource closing = new();
    private List<Hold> holds = [];
    private TrainingDraft? draft;
    private WallPhotoEditor? editor;
    private TrainingAreaEditor? areaEditor;
    private IDisposable? flushRegistration;
    private Guid resetToken = Guid.NewGuid();
    private string? message;
    private bool stale;
    private bool polling;
    private bool disposed;
    private bool showAreas;
    private bool watched;       // the live view of the detection is on the page, also for a while after its end
    private readonly TrainingFocusCursor focus = new();

    [Parameter]
    [EditorRequired]
    public Guid ProjectId { get; set; }

    [Inject]
    private ITrainingDraftService Drafts { get; set; } = default!;

    /// <summary>Raised once a version was confirmed: the page shows the project's new state.</summary>
    [Parameter]
    public EventCallback OnConfirmed { get; set; }

    private string? FinishBlocked =>
        editor?.HasUnsavedChanges == true || areaEditor?.HasUnsavedChanges == true ? "Save your changes first."
        : stale ? "Load the newest labels first."
        : null;

    [Inject]
    private CircuitEditFlush EditFlush { get; set; } = default!;

    [Inject]
    private TrainingMergeSplitService MergeSplit { get; set; } = default!;

    private bool Watching => watched || draft?.Detection is TrainingDetectionState.Pending or TrainingDetectionState.Running;

    private string PhotoUrl => $"/api/wall-training/projects/{ProjectId}/preview";

    protected override async Task OnParametersSetAsync()
    {
        await LoadAsync();
    }

    protected override void OnAfterRender(bool firstRender)
    {
        if (!RendererInfo.IsInteractive)
        {
            return;
        }

        flushRegistration ??= EditFlush.Register(InvokeAsync, FlushForDeployAsync, () => new EditFlushTarget("training labels", null, null));
        if (!polling && draft?.Detection is TrainingDetectionState.Pending or TrainingDetectionState.Running)
        {
            polling = true;
            _ = PollAsync();
        }
    }

    private async Task LoadAsync()
    {
        draft = await Drafts.GetAsync(ProjectId);
        MergeSplit.PageStamp = draft?.Stamp;
        holds = draft is null ? [] : [.. draft.Labels.Holds.Select(h => TrainingHoldMapper.ToHold(h, ProjectId))];
        resetToken = Guid.NewGuid();
    }

    // On from the end of the live view: the labels may not have been read again yet.
    private async Task LeaveWatchAsync()
    {
        if (draft?.Detection is TrainingDetectionState.Pending or TrainingDetectionState.Running)
        {
            await LoadAsync();
        }

        watched = false;
    }

    // Until the detector is done; the page may be closed meanwhile, detection goes on without it.
    private async Task PollAsync()
    {
        using var timer = new PeriodicTimer(PollEvery);
        try
        {
            while (!disposed && await timer.WaitForNextTickAsync(closing.Token))
            {
                var done = false;
                await InvokeAsync(async () =>
                {
                    await LoadAsync();
                    done = draft?.Detection is not (TrainingDetectionState.Pending or TrainingDetectionState.Running);
                    StateHasChanged();
                });
                if (done)
                {
                    break;
                }
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
            // The page closed while it looked.
        }
        finally
        {
            polling = false;
        }
    }

    private async Task SaveAsync(WallPhotoEditor.BatchChanges changes)
    {
        await writes.WaitAsync();
        try
        {
            // A save that did not happen stays pending in the editor, and the pre-deploy flush reports it as not saved.
            changes.Rejected = draft is null || !(await TrySaveAsync(stamp =>
                Drafts.SaveAsync(ProjectId, stamp, new TrainingDraftChanges(changes.Added, changes.Updated, changes.Deleted)))).Accepted;
            answers.EveryHold = null;       // said about the outlines before this change
        }
        finally
        {
            writes.Release();
        }
    }

    // The list of holds not checked yet after a save (a fixed or deleted hold leaves it). The editor's own holds stay as
    // they are, and so does the page's stamp: it is the one this save was given.
    private async Task RefreshUncheckedAsync(int stamp)
    {
        if (await Drafts.GetAsync(ProjectId) is not { } fresh || draft is null)
        {
            return;
        }

        draft = draft with { Unchecked = fresh.Unchecked, Labels = fresh.Labels, Stamp = stamp };
        focus.Follow(draft.Unchecked ?? []);
    }

    // Steps through the holds nobody checked yet; the editor only looks at each one, nothing changes.
    private void Step(int by) => focus.Step(draft?.Unchecked ?? [], by);

    // Merge, split and their undo saved the draft themselves: the editor shows the saved holds again.
    private Task RestructuredAsync()
    {
        message = null;
        stale = false;
        answers.EveryHold = null;
        return LoadAsync();
    }

    private async Task ShowAreasAsync(bool areas)
    {
        if (areas && !showAreas && editor?.HasUnsavedChanges == true)
        {
            message = "Save or undo the hold changes first.";
            return;
        }

        if (!areas && showAreas && areaEditor?.HasUnsavedChanges == true)
        {
            message = "Save or remove the drawn areas first.";
            return;
        }

        // Only the shown layer has a live component; the other one's reference would point at a removed one.
        editor = areas ? null : editor;
        areaEditor = areas ? areaEditor : null;
        showAreas = areas;
        message = null;
        await LoadAsync();
    }

    private async Task<bool> SaveAreasAsync(IReadOnlyList<TrainingArea> areas, bool wholeImageChecked)
    {
        if (draft is null)
        {
            return false;
        }

        TrainingSaveFeedback feedback;
        try
        {
            feedback = TrainingSaveFeedback.From(await Drafts.SaveAreasAsync(ProjectId, draft.Stamp, areas, wholeImageChecked), draft.Stamp);
        }
        catch (Exception ex) when (ex is TrainingRefusedException or UnauthorizedAccessException)
        {
            feedback = TrainingSaveFeedback.Refused(ex.Message, draft.Stamp);
        }

        stale = feedback.Stale;
        message = feedback.Accepted ? "Areas saved." : feedback.Message;
        if (feedback.Accepted)
        {
            if (draft.Labels.WholeImageChecked != wholeImageChecked)
            {
                answers.EveryHold = wholeImageChecked ? true : null;
            }

            await LoadAsync();
        }

        // Called from the area editor through a plain delegate, so this page renders its message and count itself.
        StateHasChanged();
        return feedback.Accepted;
    }

    private async Task ReloadAsync()
    {
        message = null;
        stale = false;
        answers.EveryHold = null;       // said about other labels
        await LoadAsync();
    }

    private async Task RetryAsync()
    {
        try
        {
            await Drafts.RetryDetectionAsync(ProjectId);
            await LoadAsync();
        }
        catch (Exception ex) when (ex is TrainingRefusedException or UnauthorizedAccessException)
        {
            message = ex.Message;
        }
    }

    private async Task<EditFlushOutcome> FlushForDeployAsync()
    {
        if (showAreas)
        {
            return areaEditor is null ? EditFlushOutcome.NothingToSave : await areaEditor.FlushAsync();
        }

        return editor is null ? EditFlushOutcome.NothingToSave : TrainingSaveFeedback.FlushOutcome(await editor.FlushForDeployAsync());
    }

    // The token source is only cancelled, never disposed: the polling loop may still be reading it.
    public void Dispose()
    {
        disposed = true;
        closing.Cancel();
        flushRegistration?.Dispose();
    }
}
