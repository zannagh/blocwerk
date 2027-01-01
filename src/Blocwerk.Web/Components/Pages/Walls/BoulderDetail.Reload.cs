// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Pages.Walls.BoulderPage;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.State;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <content>What brings the page up to date: a change on the wall, and the offline queue reaching the server.</content>
public partial class BoulderDetail
{
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            // Attempts, ratings, favourites and comments are written by the DOM handler in
            // offline-actions.js, never by this component. This is how the page learns that
            // the queue reached the server and pulls the real state back down.
            _selfRef = DotNetObjectReference.Create(this);
            try
            {
                await JS.InvokeVoidAsync("blocwerkOfflineActions.registerRefresh", _selfRef, System.Diagnostics.Stopwatch.GetElapsedTime(_startedAt).TotalMilliseconds);
            }
            catch (Exception)
            {
                // Never let a missing/failed interop take the page down: without the callback
                // the queue still delivers, the page just needs a manual reload to catch up.
            }
        }

    }

    public async ValueTask DisposeAsync()
    {
        _ = Turn.LeaveAsync();
        Cache.Changed -= OnCacheChanged;
        _statsFeed?.Dispose();
        if (_selfRef != null)
        {
            try
            {
                await JS.InvokeVoidAsync("blocwerkOfflineActions.unregisterRefresh", _selfRef);
            }
            catch (Exception)
            {
                // The circuit is usually already gone by the time a component is disposed —
                // precisely the case this whole feature exists for — and JS.InvokeVoidAsync
                // then throws JSDisconnected/ObjectDisposed/TaskCanceled depending on how it
                // died. A dispose path must swallow all of them; the JS side drops the stale
                // reference on its own when invoking it fails.
            }

            _selfRef.Dispose();
            _selfRef = null;
        }
    }

    /// <summary>
    /// Called by offline-actions.js after the queue actually delivered something (and after a
    /// circuit reconnect). Everything the four queued actions can touch is re-read here, so the
    /// optimistic <c>bw-opt-*</c> classes are replaced by a normal server render.
    /// </summary>
    [JSInvokable]
    public async Task OnOfflineQueueFlushed()
    {
        if (IsPublicGuest) return;

        // Each read-back is independent: the four queued actions land in four different places, and
        // one of them failing says nothing about the other three. Running them under a single
        // try/catch meant a failed favourite read skipped the comment and activity reloads
        // entirely, so a comment that HAD reached the server never appeared until the next
        // navigation.
        Func<Task>? activity = _activityFeed is { } feed ? feed.ReloadAsync : null;
        Func<Task>? comments = _commentList is { } list ? list.ReloadAsync : null;
        Func<Task>? videos = _betaVideos is { } clips ? clips.ReloadAsync : null;

        var failure = await ReloadSequence.RunAsync(
            async () =>
            {
                await LoadBoulder();
                if (!_viewer.IsAnonymous)
                {
                    _isFavorite = await FeedbackService.IsFavoritedAsync(BoulderId);
                    _isProject = ShowsProjects && await ProjectService.IsProjectAsync(BoulderId);
                    _rating = await FeedbackService.GetRatingAsync(BoulderId);
                }
            },
            activity,
            comments,
            videos);

        if (failure != null)
        {
            // The action itself is already saved server-side; only the read-back failed.
            // Say so instead of leaving a stale page that looks like nothing happened.
            // Not "try again": what the person did is saved, only the page is old.
            var text = ActionErrorText.Describe(failure, Logger, "Synced, but the page could not refresh", WallId, "Reload the page.");
            await InvokeAsync(() => ShowToast(text));
        }

        await InvokeAsync(StateHasChanged);
    }

    /// <summary>
    /// Live-refresh when this boulder (or its wall) changes on any circuit — so a co-owner's revise
    /// or grade change appears without a reload. Skipped for anonymous share viewers (their reads go
    /// through the uncached share path) and while the name/grade form is open, so a background reload
    /// never discards an in-progress edit.
    /// </summary>
    private void OnCacheChanged(WallCacheChange change)
    {
        // Share viewers are skipped by TOKEN, not only by _viewer.IsAnonymous: a signed-in viewer following
        // a share link has _viewer.IsAnonymous == false even with no membership on this wall, and their
        // reads go through the uncached share path that this cache signal says nothing about.
        if (change.Scope == WallCacheChangeScope.WallList || _viewer.IsAnonymous || !string.IsNullOrEmpty(ShareToken))
        {
            return;
        }

        if (change.BoulderId != BoulderId && change.WallId != WallId)
        {
            return;
        }

        _ = InvokeAsync(ReadChangedAsync);
    }

    private async Task ReadChangedAsync()
    {
        try
        {
            await LoadBoulder();
            if (_boulder != null)
            {
                // ShownHolds.HoldIds is NOT set from the raw holds here: ResolveRenderHoldsAsync
                // below owns it, and seeding it from the current generation first is how the ids
                // and the holds on screen came to describe different generations.

                // A promote on another circuit moves the wall's generation and the boulder's
                // lineage under us, so the cached answer would be stale exactly when it matters.
                await ShownHolds.ResolveHistoricGenerationAsync();
                if (!ShownHolds.CanViewHistoric)
                {
                    // Nothing older left to show: drop out of "Then" rather than labelling
                    // today's wall as the old one.
                    ShownHolds.ShowHistoric = false;
                }

                await ShownHolds.ResolveRenderHoldsAsync();
                await ShownHolds.LoadWallHoldsAsync();
                await PanelView.LoadAsync();
            }

            if (!_holdsFirstDrawing)
            {
                StateHasChanged();
            }
        }
        catch (Exception ex)
        {
            Logger.LogFailedRead(ex, "changed state", this);
            // A transient reload failure should leave the current view in place, not crash it.
        }
    }

    /// <summary>
    /// Re-reads the boulder through the SAME path the initial load used. The share path must stay on
    /// <c>GetBoulderByShareTokenAsync</c>: the cached read is filtered by wall membership, so for a
    /// signed-in viewer who is NOT a member of this wall it returns null and a reload would blank the
    /// page they were legitimately shown. Anonymous viewers hit the same wall by a different route
    /// (no user at all), so the branch is on the token, not on <c>_viewer.IsAnonymous</c>.
    /// </summary>
    private async Task LoadBoulder()
    {
        var id = BoulderId;
        var read = ++_boulderReads;
        var boulder = !string.IsNullOrEmpty(ShareToken)
            ? await BoulderService.GetBoulderByShareTokenAsync(id, ShareToken)
            : await Cache.GetBoulderAsync(id);

        // The page may show another boulder by now, or a later read of this one has answered first. One that has only begun
        // does not count: it may still fail.
        if (id != BoulderId || read < _boulderLanded)
        {
            return;
        }

        _boulderLanded = read;
        _boulder = boulder;
        if (string.IsNullOrEmpty(ShareToken) && !_viewer.IsAnonymous)
        {
            var summary = await AttemptService.GetBoulderSummaryForUserAsync(id);
            _summary = id == BoulderId ? summary : _summary;
        }

        // On a share link too: a member who logs there is asked there.
        await (_gradeVotes?.ReloadAsync() ?? Task.CompletedTask);
    }
}
