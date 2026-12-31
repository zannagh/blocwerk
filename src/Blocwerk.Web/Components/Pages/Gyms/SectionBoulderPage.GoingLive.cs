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
    private CancellationToken holdEnds;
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
        holdEnds = new CancellationTokenSource(LongestHold).Token;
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
        await Task.WhenAll(
            ReadFirstVotesAsync(id),
            ReadFirstCommentsAsync(id),
            ReadFirstClipsAsync(id));
    }

    private async Task ReadFirstVotesAsync(Guid id)
    {
        if (Services.GetService(typeof(IGradeVoteService)) is not IGradeVoteService grades)
        {
            return;
        }

        await ReadFirstAsync("grade votes", id, async end =>
        {
            firstVotes = new GradeVotesRead(id, await grades.GetAsync(id, end).WaitAsync(end));
            readVotes = firstVotes;
        });
        await ReadFirstTalkAsync(firstVotes);
    }

    private async Task ReadFirstTalkAsync(GradeVotesRead? read)
    {
        if (read is null || Services.GetService(typeof(IGradeDisputeThreadService)) is not IGradeDisputeThreadService talks)
        {
            return;
        }

        await ReadFirstAsync("grade discussion", read.BoulderId, async end =>
        {
            var threads = new List<GradeDisputeThread>();
            foreach (var block in read.Blocks)
            {
                if (await talks.GetAsync(read.BoulderId, block.Lap, ct: end).WaitAsync(end) is { } thread)
                {
                    threads.Add(thread);
                }
            }

            firstTalk = new GradeDiscussionRead(read.BoulderId, threads);
        });
    }

    private async Task ReadFirstCommentsAsync(Guid id)
    {
        if (Services.GetService(typeof(ICommentService)) is not ICommentService talk)
        {
            return;
        }

        await ReadFirstAsync("comments", id, async end =>
        {
            var (items, total) = await talk.GetCommentsAsync(id, 0, CommentList.PageSize).WaitAsync(end);
            firstComments = new CommentsRead(id, items, total);
        });
    }

    private async Task ReadFirstClipsAsync(Guid id)
    {
        if (Services.GetService(typeof(IBetaVideoService)) is not IBetaVideoService videos)
        {
            return;
        }

        await ReadFirstAsync("clips", id, async end => firstClips =
            new BetaVideosRead(id, await BetaVideosRead.ForViewerAsync(videos, id, null, isAnonymous: false).WaitAsync(end)));
    }

    // Never longer than the hold: the page does not wait for a card. Without its read the card reads for itself.
    private async Task ReadFirstAsync(string what, Guid boulderId, Func<CancellationToken, Task> read)
    {
        var end = holdEnds;
        if (end.IsCancellationRequested)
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
}
