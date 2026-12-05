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
    private IDisposable? flushRegistration;
    private Guid resetToken = Guid.NewGuid();
    private string? message;
    private bool stale;
    private bool polling;

    [Parameter]
    [EditorRequired]
    public Guid ProjectId { get; set; }

    [Inject]
    private ITrainingDraftService Drafts { get; set; } = default!;

    [Inject]
    private CircuitEditFlush EditFlush { get; set; } = default!;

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
        holds = draft is null ? [] : [.. draft.Labels.Holds.Select(h => TrainingHoldMapper.ToHold(h, ProjectId))];
        resetToken = Guid.NewGuid();
    }

    // Until the detector is done; the page may be closed meanwhile, detection goes on without it.
    private async Task PollAsync()
    {
        using var timer = new PeriodicTimer(PollEvery);
        try
        {
            while (await timer.WaitForNextTickAsync(closing.Token))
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
        catch (OperationCanceledException)
        {
            // The page closed.
        }
        finally
        {
            polling = false;
        }
    }

    private async Task SaveAsync(WallPhotoEditor.BatchChanges changes)
    {
        if (draft is null)
        {
            return;
        }

        try
        {
            var result = await Drafts.SaveAsync(ProjectId, draft.Stamp, new TrainingDraftChanges(changes.Added, changes.Updated, changes.Deleted));
            stale = result.Outcome == TrainingSaveOutcome.Stale;
            message = result.Outcome switch
            {
                TrainingSaveOutcome.Saved => null,
                TrainingSaveOutcome.Stale => "These labels were saved meanwhile from another page, so this change was not saved.",
                _ => "This photo can no longer be changed.",
            };
            draft = draft with { Stamp = result.Stamp };
        }
        catch (Exception ex) when (ex is TrainingRefusedException or UnauthorizedAccessException)
        {
            message = ex.Message;
        }
    }

    private async Task ReloadAsync()
    {
        message = null;
        stale = false;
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

    private async Task<EditFlushOutcome> FlushForDeployAsync() =>
        editor is null ? EditFlushOutcome.NothingToSave : (await editor.FlushForDeployAsync()).Outcome;

    public void Dispose()
    {
        closing.Cancel();
        closing.Dispose();
        flushRegistration?.Dispose();
    }
}
