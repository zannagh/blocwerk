// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining.Bundles;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Administration;

/// <summary>Which photos wait, which one is looked at, and the last decision for Undo.</summary>
public partial class WallTrainingReviewPanel : IAsyncDisposable
{
    private TrainingReviewCounts? counts;
    private IReadOnlyList<TrainingReviewItem> items = [];
    private IReadOnlyList<TrainingReviewItem> decided = [];
    private readonly HashSet<Guid> ticked = [];
    private TrainingReviewView? view;
    private int index;
    private bool outlines = true;
    private bool busy;
    private IReadOnlyList<Guid>? rejecting;
    private bool rejectingDecided;
    private TrainingDecision? last;
    private string? message;
    private int said;
    private DotNetObjectReference<WallTrainingReviewPanel>? self;
    private IJSObjectReference? keys;

    [Inject]
    private ITrainingReviewService Review { get; set; } = null!;

    [Inject]
    private IJSRuntime JS { get; set; } = null!;

    [Inject]
    private ILogger<WallTrainingReviewPanel> Logger { get; set; } = null!;

    /// <summary>The toast's words. Each time they are set it appears anew, also with the same words as before.</summary>
    private string? Toast
    {
        get => message;
        set => (message, said) = (value, said + 1);
    }

    private TrainingReviewItem? Current => items.Count == 0 ? null : items[Math.Min(index, items.Count - 1)];

    /// <summary>A, N, L and U on a keyboard, while one photo is shown.</summary>
    [JSInvokable]
    public async Task OnKey(string key, string? onScreen)
    {
        // A key pressed while the next photo was on its way was meant for the one still shown.
        var stale = key != "u" && Current?.BundleId.ToString() != onScreen;
        if (view != TrainingReviewView.One || rejecting is not null || busy || stale)
        {
            return;
        }

        await ((key, Current) switch
        {
            ("u", _) => UndoAsync(),
            ("a", { } item) => ApproveAsync(item.BundleId),
            _ => Task.CompletedTask,
        });
        if (key == "n" && Current is { } shown)
        {
            AskReason([shown.BundleId], change: false);
        }
        else if (key == "l")
        {
            Later();
        }

        StateHasChanged();
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (keys is not null)
            {
                await keys.InvokeVoidAsync("stop");
                await keys.DisposeAsync();
            }
        }
        catch (JSDisconnectedException)
        {
            // The page is gone, and its listener with it.
        }

        self?.Dispose();
    }

    protected override Task OnInitializedAsync() => LoadAsync();

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
        {
            return;
        }

        // A phone starts with one photo at a time, a wide window with the grid.
        var wide = false;
        try
        {
            self = DotNetObjectReference.Create(this);
            await using var module = await JS.InvokeAsync<IJSObjectReference>("import", "/js/training-review.js");
            keys = await module.InvokeAsync<IJSObjectReference>("start", self);
            wide = await keys.InvokeAsync<bool>("wide");
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException)
        {
            Logger.LogDebug(ex, "The review keys could not be set up.");
        }

        view ??= wide ? TrainingReviewView.Grid : TrainingReviewView.One;
        StateHasChanged();
    }

    private string Pressed(TrainingReviewView which) => view == which ? "true" : "false";

    private async Task ShowAsync(TrainingReviewView which)
    {
        view = which;
        Toast = null;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            counts = await Review.CountsAsync();
            if (view == TrainingReviewView.Decided)
            {
                // Its own list only: the waiting photos' outlines are read when they are shown.
                decided = await Review.ListAsync(decided: true);
                return;
            }

            (items, decided) = (await Review.ListAsync(), []);
            ticked.IntersectWith(items.Select(i => i.BundleId));
            index = Math.Clamp(index, 0, Math.Max(0, items.Count - 1));
        }
        catch (Exception ex)
        {
            Toast = ActionErrorText.Sentence(ex, Logger, "The photos could not be loaded. Reload the page and try again.");
        }
    }

    private void Tick(Guid bundleId)
    {
        if (!ticked.Remove(bundleId))
        {
            ticked.Add(bundleId);
        }
    }

    private void OpenTicked()
    {
        index = Math.Max(0, items.ToList().FindIndex(i => ticked.Contains(i.BundleId)));
        ticked.Clear();
        view = TrainingReviewView.One;
    }

    private void Later() => index = items.Count == 0 ? 0 : (index + 1) % items.Count;

    private void AskReason(IReadOnlyList<Guid> bundleIds, bool change)
    {
        rejecting = bundleIds;
        rejectingDecided = change;
    }

    private Task ApproveAsync(Guid bundleId) => DecideAsync([bundleId], approve: true, null);

    private Task ApproveTickedAsync() => DecideAsync([.. ticked], approve: true, null);

    private async Task RejectAsync(TrainingRejectReason? reason)
    {
        var ids = rejecting;
        rejecting = null;
        if (ids is null)
        {
            return;
        }

        if (rejectingDecided)
        {
            var seen = SeenAt(ids[0]);
            await ChangeAsync(() => Review.RejectAsync(ids[0], reason, seen));
        }
        else
        {
            await DecideAsync(ids, approve: false, reason);
        }
    }

    private Task ChangeToApprovedAsync(Guid bundleId) => ChangeAsync(() => Review.ApproveAsync(bundleId, SeenAt(bundleId)));

    private DateTimeOffset? SeenAt(Guid bundleId) => decided.FirstOrDefault(i => i.BundleId == bundleId)?.DecidedAt;

    private Task ChangeAsync(Func<Task<bool>> change) => RunAsync(async () =>
    {
        last = null;
        Toast = await change() ? "Changed." : "Somebody else changed or withdrew it meanwhile. It is left as it is now.";
    });

    private Task DecideAsync(IReadOnlyList<Guid> bundleIds, bool approve, TrainingRejectReason? reason) => RunAsync(async () =>
    {
        var decision = await Review.DecideWaitingAsync(bundleIds, approve, reason);
        last = decision.BundleIds.Count > 0 ? decision : null;
        Toast = Said(decision, reason);
        ticked.Clear();
    });

    private Task UndoAsync() => last is not { } decision ? Task.CompletedTask : RunAsync(async () =>
    {
        var undone = await Review.UndoAsync(decision);
        last = null;
        Toast = undone == decision.BundleIds.Count ? "Undone." : "Changed meanwhile, so not everything was undone.";
    });

    private async Task RunAsync(Func<Task> action)
    {
        if (busy)
        {
            return;
        }

        busy = true;
        try
        {
            await action();
            await LoadAsync();
        }
        catch (Exception ex)
        {
            // The toast now speaks of what failed, so its Undo must not reach back to an earlier decision.
            last = null;
            var failed = ActionErrorText.Sentence(ex, Logger, "That did not work. Reload the page and try again.");
            await LoadAsync();
            Toast = failed;
        }
        finally
        {
            busy = false;
        }
    }

    private static string Said(TrainingDecision decision, TrainingRejectReason? reason)
    {
        var count = decision.BundleIds.Count;
        var done = count switch
        {
            0 => string.Empty,
            _ when !decision.Approve => reason is null ? "Not used." : $"Not used: {TrainingReviewText.Label(reason).ToLowerInvariant()}.",
            1 => "Photo approved.",
            _ => $"{count} photos approved.",
        };
        var skipped = decision.Skipped == 0 ? string.Empty : $"{decision.Skipped} changed meanwhile and left as it is.";
        return $"{done} {skipped}".Trim();
    }
}
