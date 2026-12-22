// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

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

    private Task? _firstLoad;
    private bool _holdsFirstDrawing;
    private GradeVotesRead? _firstVotes;

    [Inject]
    private IGradeVoteService GradeVoteService { get; set; } = null!;

    [Inject]
    private BoulderPageTurn Turn { get; set; } = null!;

    public override async Task SetParametersAsync(ParameterView parameters)
    {
        // After another boulder there is no HTML of this one to keep: the other would stand under the new address.
        if (_firstLoad is not null || _holdsFirstDrawing || !RendererInfo.IsInteractive || Turn.LeftJustNow)
        {
            await base.SetParametersAsync(parameters);
            return;
        }

        parameters.SetParameterProperties(this);
        Cache.Changed += OnCacheChanged;
        _holdsFirstDrawing = true;
        _firstLoad = LoadRouteAsync();
        await Task.WhenAny(_firstLoad, Task.Delay(LongestHold));
        _holdsFirstDrawing = false;

        // Draws the page, or "Loading..." when the load is not through: never half of it. OnParametersSetAsync returns the
        // load, so the page is drawn again at its end, and an error in it is this component's as always.
        await base.SetParametersAsync(ParameterView.Empty);
    }

    // With the page's own load, so that the votes are there in the same drawing. Without them the card reads for itself.
    private async Task ReadFirstVotesAsync()
    {
        _firstVotes = null;
        if (_isAnonymous || _boulder is not { IsDraft: false } boulder)
        {
            return;
        }

        try
        {
            _firstVotes = new GradeVotesRead(boulder.Id, await GradeVoteService.GetAsync(boulder.Id));
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "The grade votes of boulder {BoulderId} could not be read with the page", boulder.Id);
        }
    }
}
