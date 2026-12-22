// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Diagnostics;
using Blocwerk.Core.Grades;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.State;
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

    [Inject]
    private IGradeVoteService GradeVoteService { get; set; } = null!;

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
        await base.SetParametersAsync(ParameterView.Empty);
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
}
