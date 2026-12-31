// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.State.Live;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// From the server's finished HTML to the live page. The live one takes over the made-up names the HTML shows, and reads
/// before it draws for the first time, so that nothing is taken away or moves; as a wall's boulder page does.
/// </summary>
public partial class SectionBoulderPage
{
    private const string TicketKey = "section-boulder-names";

    // Longer than this the finished HTML would look ready while its buttons are not: then "Loading..." is drawn.
    private static readonly TimeSpan LongestHold = TimeSpan.FromSeconds(2);

    private bool started;
    private bool holdsFirstDrawing;
    private bool readsFirstCards;
    private Task? firstLoad;
    private PersistingComponentStateSubscription? persisting;
    private GradeVotesRead? firstVotes;
    private GradeDiscussionRead? firstTalk;
    private CommentsRead? firstComments;
    private BetaVideosRead? firstClips;

    /// <inheritdoc/>
    public override async Task SetParametersAsync(ParameterView parameters)
    {
        parameters.SetParameterProperties(this);
        var first = !started;
        started = true;
        if (!first || !await FollowsFinishedHtmlAsync())
        {
            await base.SetParametersAsync(ParameterView.Empty);
            return;
        }

        (holdsFirstDrawing, readsFirstCards) = (true, true);
        var load = LoadRouteAsync();
        firstLoad = load;
        await Task.WhenAny(load, Task.Delay(LongestHold));

        // A load that never had to wait is still inside the drawing that made this page.
        await Task.Yield();
        holdsFirstDrawing = false;
        var drawing = base.SetParametersAsync(ParameterView.Empty);

        // For this drawing only: a card made later on the same page would show what was deleted meanwhile.
        (readsFirstCards, firstVotes, firstTalk, firstComments, firstClips) = (false, null, null, null, null);
        await drawing;
    }

    private Task? TakeFirstLoad()
    {
        var load = firstLoad;
        firstLoad = null;
        return load;
    }

    // In the server's render this leaves the ticket in the page; in the live one it takes the names it stands for.
    private async Task<bool> FollowsFinishedHtmlAsync()
    {
        if (Services.GetService(typeof(PersistentComponentState)) is not PersistentComponentState state
            || Services.GetService(typeof(SectionNames)) is not SectionNames names)
        {
            return false;
        }

        if (!RendererInfo.IsInteractive)
        {
            persisting = state.RegisterOnPersisting(
                async () =>
                {
                    if (detail is not null && names.HandOff((await CurrentUser.GetCurrentUserAsync()).Id, BoulderId) is { } made)
                    {
                        state.PersistAsJson(TicketKey, made);
                    }
                },
                RenderMode.InteractiveServer);
            return false;
        }

        return state.TryTakeFromJson<string>(TicketKey, out var ticket) && ticket is not null
            && names.TakeOver(ticket, (await CurrentUser.GetCurrentUserAsync()).Id, BoulderId);
    }

    // With the page's own load, so that the cards are there in the same drawing: what comes later moves what is below it.
    private async Task ReadFirstCardsAsync()
    {
        if (!readsFirstCards || detail is null)
        {
            return;
        }

        var id = BoulderId;
        try
        {
            if (Services.GetService(typeof(IGradeVoteService)) is IGradeVoteService grades)
            {
                firstVotes = new GradeVotesRead(id, await grades.GetAsync(id));
                readVotes = firstVotes;
                await ReadFirstTalkAsync(firstVotes);
            }

            if (Services.GetService(typeof(ICommentService)) is ICommentService talk)
            {
                var (items, total) = await talk.GetCommentsAsync(id, 0, CommentList.PageSize);
                firstComments = new CommentsRead(id, items, total);
            }

            if (Services.GetService(typeof(IBetaVideoService)) is IBetaVideoService videos)
            {
                firstClips = new BetaVideosRead(id, await BetaVideosRead.ForViewerAsync(videos, id, null, isAnonymous: false));
            }
        }
        catch (Exception ex)
        {
            // Each card reads for itself and says what went wrong.
            Logger.LogWarning(ex, "The cards of boulder {BoulderId} could not be read with the page", id);
        }
    }

    private async Task ReadFirstTalkAsync(GradeVotesRead read)
    {
        if (Services.GetService(typeof(IGradeDisputeThreadService)) is not IGradeDisputeThreadService talks)
        {
            return;
        }

        var threads = new List<GradeDisputeThread>();
        foreach (var block in read.Blocks)
        {
            if (await talks.GetAsync(read.BoulderId, block.Lap) is { } thread)
            {
                threads.Add(thread);
            }
        }

        firstTalk = new GradeDiscussionRead(read.BoulderId, threads);
    }
}
