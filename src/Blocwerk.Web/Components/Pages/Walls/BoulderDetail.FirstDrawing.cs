// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Diagnostics;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.State;
using Blocwerk.Web.State.Live;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <content>
/// The live page reads before it draws for the first time. Blazor leaves the server's finished HTML standing until that
/// first drawing; a page that draws "Loading..." first takes the boulder away again for a moment.
/// </content>
public partial class BoulderDetail
{
    /// <summary>Longer than this the finished HTML would look ready while its buttons are not: then "Loading..." is drawn.</summary>
    private static readonly TimeSpan LongestHold = TimeSpan.FromSeconds(2);

    // The first boulder's load, until the page is asked for another one: that one never waits for it.
    private Task? _firstLoad;
    private long _startedAt;
    private bool _holdsFirstDrawing;
    private CancellationToken _holdEnds;
    private GradeVotesRead? _firstVotes;
    private CommentsRead? _firstComments;
    private BetaVideosRead? _firstVideos;
    private BoulderVariantsRead? _firstVariants;

    [Inject]
    private IServiceProvider Services { get; set; } = null!;

    // The clock the hold is timed on. The app's own; a test that compares what is read gives one that never runs out.
    private TimeProvider HoldClock => Services.GetService(typeof(TimeProvider)) as TimeProvider ?? TimeProvider.System;

    [Inject]
    private IGradeVoteService GradeVoteService { get; set; } = null!;

    [Inject]
    private ICommentService CommentService { get; set; } = null!;

    [Inject]
    private IBetaVideoService BetaVideoService { get; set; } = null!;

    [Inject]
    private BoulderPageTurn Turn { get; set; } = null!;

    public override async Task SetParametersAsync(ParameterView parameters)
    {
        // After another boulder there is no HTML of this one to keep: the other would stand under the new address.
        var holds = _startedAt == 0 && RendererInfo.IsInteractive && !Turn.LeftJustNow;
        _startedAt = _startedAt == 0 ? Stopwatch.GetTimestamp() : _startedAt;
        if (!holds)
        {
            await base.SetParametersAsync(parameters);
            return;
        }

        parameters.SetParameterProperties(this);
        Cache.Changed += OnCacheChanged;
        _holdsFirstDrawing = true;
        var clock = HoldClock;
        _holdEnds = new CancellationTokenSource(LongestHold, clock).Token;
        _firstLoad = LoadRouteAsync();
        await Task.WhenAny(_firstLoad, Task.Delay(LongestHold, clock));

        // A load that never had to wait is still inside the drawing that made this page. The page's own would only be queued
        // there, and come after what was read for it is cleared below.
        await Task.Yield();
        _holdsFirstDrawing = false;

        // Draws the page, or "Loading..." when the load is not through: never half of it. OnParametersSetAsync returns the
        // load, so the page is drawn again at its end, and an error in it is this component's as always.
        var drawing = base.SetParametersAsync(ParameterView.Empty);

        // For this drawing only: a list made later on the same page would show what was deleted meanwhile.
        (_firstComments, _firstVideos, _firstVariants) = (null, null, null);
        await drawing;
    }

    private Task LoadNextRouteAsync()
    {
        _firstLoad = null;
        _holdsFirstDrawing = false;
        _holdEnds = default;
        return LoadRouteAsync();
    }

    // With the page's own load, so that these are there in the same drawing: what comes later moves everything below it.
    private async Task ReadFirstCardsAsync()
    {
        (_firstVotes, _firstComments, _firstVideos, _firstVariants) = (null, null, null, null);
        if (_boulder is not { } boulder)
        {
            return;
        }

        var (id, token) = (boulder.Id, ShareToken);
        await Task.WhenAll(
            _viewer.IsAnonymous || boulder.IsDraft
                ? Task.CompletedTask
                : ReadFirstAsync("grade votes", id, async end => _firstVotes = new GradeVotesRead(id, await GradeVoteService.GetAsync(id, end).WaitAsync(end))),
            ReadFirstAsync("comments", id, async end => _firstComments = await ReadCommentsAsync(id, token).WaitAsync(end)),
            ReadFirstAsync("clips", id, async end => _firstVideos = new BetaVideosRead(
                id, await BetaVideosRead.ForViewerAsync(BetaVideoService, id, token, _viewer.IsAnonymous).WaitAsync(end))),
            ReadFirstAsync("variants", id, async end => _firstVariants = new BoulderVariantsRead(
                id, await BoulderService.GetVariantsAsync(id, token, end).WaitAsync(end))));
    }

    // Never longer than the hold: the page does not wait for a card. Without its read the card reads for itself. Each read
    // keeps its own result, so that a slow one does not cost the others their place in the first drawing.
    private async Task ReadFirstAsync(string what, Guid boulderId, Func<CancellationToken, Task> read)
    {
        var end = _holdEnds;
        if (!end.CanBeCanceled || end.IsCancellationRequested)
        {
            return;
        }

        try
        {
            await read(end);
        }
        catch (OperationCanceledException)
        {
            // Too slow for the first drawing.
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "The {What} of boulder {BoulderId} could not be read with the page", what, boulderId);
        }
    }

    // Subscribed first, as the list itself does: who the viewer is decides how a byline looks.
    private async Task<CommentsRead> ReadCommentsAsync(Guid boulderId, string? token)
    {
        if (string.IsNullOrEmpty(token))
        {
            await Cache.EnsureFeedAsync(WallId);
        }

        var (items, total) = await CommentService.GetCommentsAsync(boulderId, 0, CommentList.PageSize, token);
        return new CommentsRead(boulderId, items, total);
    }
}
