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

    [Inject]
    private IGradeVoteService GradeVoteService { get; set; } = null!;

    [Inject]
    private ICommentService CommentService { get; set; } = null!;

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
        _holdEnds = new CancellationTokenSource(LongestHold).Token;
        _firstLoad = LoadRouteAsync();
        await Task.WhenAny(_firstLoad, Task.Delay(LongestHold));
        _holdsFirstDrawing = false;

        // Draws the page, or "Loading..." when the load is not through: never half of it. OnParametersSetAsync returns the
        // load, so the page is drawn again at its end, and an error in it is this component's as always.
        var drawing = base.SetParametersAsync(ParameterView.Empty);

        // For this drawing only: a list made later on the same page would show what was deleted meanwhile.
        _firstComments = null;
        await drawing;
    }

    private Task LoadNextRouteAsync()
    {
        _firstLoad = null;
        _holdsFirstDrawing = false;
        _holdEnds = default;
        return LoadRouteAsync();
    }

    // With the page's own load, so that the votes are there in the same drawing, but never longer than the hold: the page
    // does not wait for them. Without them the card reads for itself.
    private async Task ReadFirstVotesAsync()
    {
        _firstVotes = null;
        var end = _holdEnds;
        if (!end.CanBeCanceled || end.IsCancellationRequested || _isAnonymous || _boulder is not { IsDraft: false } boulder)
        {
            return;
        }

        try
        {
            _firstVotes = new GradeVotesRead(boulder.Id, await GradeVoteService.GetAsync(boulder.Id, end).WaitAsync(end));
        }
        catch (OperationCanceledException)
        {
            // Too slow for the first drawing.
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "The grade votes of boulder {BoulderId} could not be read with the page", boulder.Id);
        }
    }

    // The same for the comments: a list that comes later moves everything below it.
    private async Task ReadFirstCommentsAsync()
    {
        _firstComments = null;
        var end = _holdEnds;
        if (!end.CanBeCanceled || end.IsCancellationRequested || _boulder is not { } boulder)
        {
            return;
        }

        try
        {
            _firstComments = await ReadCommentsAsync(boulder.Id, ShareToken).WaitAsync(end);
        }
        catch (OperationCanceledException)
        {
            // Too slow for the first drawing.
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "The comments of boulder {BoulderId} could not be read with the page", boulder.Id);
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
