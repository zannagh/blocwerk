// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// One boulder of a gym's section: what it is, the reader's log, stars and grade vote. <see cref="ISectionBoulderService"/>
/// decides who reads it and who takes part. Nobody else's log is on it.
/// </summary>
public partial class SectionBoulderPage : IAsyncDisposable
{
    private SectionBoulderDetail? detail;
    private RatingInfo rating = new(null, 0, null);
    private GradeReader reads = new(Font: true);
    private bool loading = true;
    private string? error;
    private GradeVotes? votes;
    private GradeVotesRead? readVotes;
    private SectionBoulderLogs? logs;
    private BoulderComments? comments;
    private BoulderBetaVideos? clips;
    private Guid readerId;
    private DotNetObjectReference<SectionBoulderPage>? self;

    /// <summary>Gets or sets the gym of the route.</summary>
    [Parameter]
    public Guid GymId { get; set; }

    /// <summary>Gets or sets the boulder of the route.</summary>
    [Parameter]
    public Guid BoulderId { get; set; }

    [Inject]
    private ISectionBoulderService Boulders { get; set; } = null!;

    [Inject]
    private IBoulderFeedbackService Feedback { get; set; } = null!;

    [Inject]
    private ICurrentUserService CurrentUser { get; set; } = null!;

    [Inject]
    private IJSRuntime Js { get; set; } = null!;

    [Inject]
    private NavigationManager Navigation { get; set; } = null!;

    [Inject]
    private ILogger<SectionBoulderPage> Logger { get; set; } = null!;

    /// <summary>Gets what the page shows, or null.</summary>
    internal SectionBoulderDetail? Shown => detail;

    private Guid? BarGymId => detail!.MayBar ? GymId : null;

    private string SectionHref => SectionPage.Href(GymId, detail!.SectionId) + (detail.Boulder.IsArchived ? "?archive=true" : null);

    // What it looks like, since when it stands there, and who added it, where they are named in gyms.
    private string Facts => string.Join(" \u00b7 ", new[]
    {
        SectionBoulderRow.Meta(detail!.Boulder),
        detail.Boulder.SetOn is { } day ? $"Set {SectionPage.Day(day)}" : null,
        detail.AddedByReader ? "Added by you" : detail.AddedBy is { } name ? $"Added by {name}" : null,
    }.Where(f => !string.IsNullOrEmpty(f)));

    // The one thing that explains the page best: why it is not for everybody, why nothing can be logged, or that it is gone.
    private string? Note => detail switch
    {
        { Boulder.IsTakenDown: true } => "This boulder was taken down. Only the gym's team and whoever added it see it.",
        { SectionIsArchived: true } => "This section is closed. Only the gym's admins and moderators see it.",
        { MayTakePart: false } => GymClimberAccess.NotNow,
        { Boulder.IsArchived: true } => "This boulder is gone from the wall. You can still log it.",
        _ => null,
    };

    /// <summary>The address of a boulder.</summary>
    internal static string Href(Guid gymId, Guid boulderId) => $"/gyms/{gymId}/boulders/{boulderId}";

    /// <summary>
    /// Called by offline-actions.js once a log or a rating has reached the server, and after the page reconnected: reads
    /// everything on the page that such an action changes.
    /// </summary>
    /// <returns>A task that completes when the page shows it.</returns>
    [JSInvokable]
    public Task OnOfflineQueueFlushed() => InvokeAsync(async () =>
    {
        try
        {
            await ReloadAsync();
            await Task.WhenAll(
                votes?.ReloadAsync() ?? Task.CompletedTask,
                logs?.ReloadAsync() ?? Task.CompletedTask,
                comments?.ReloadAsync() ?? Task.CompletedTask,
                clips?.ReloadAsync() ?? Task.CompletedTask);
        }
        catch (Exception ex)
        {
            // What the person did is saved; only the page is old.
            Logger.LogWarning(ex, "The page of boulder {BoulderId} could not be read again", BoulderId);
        }

        StateHasChanged();
    });

    /// <summary>Takes the reader's stars back. Unlike giving them this needs the live page, as on a wall's boulder.</summary>
    /// <returns>A task that completes when the page shows it.</returns>
    internal async Task ClearRatingAsync()
    {
        error = null;
        try
        {
            await Feedback.RemoveRatingAsync(BoulderId);
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            error = ActionErrorText.Describe(ex, Logger, "Your rating was not cleared", wallId: null);
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        feed?.Dispose();
        if (self is null)
        {
            return;
        }

        try
        {
            await Js.InvokeVoidAsync("blocwerkOfflineActions.unregisterRefresh", self);
        }
        catch (Exception ex)
        {
            // The circuit is usually gone by now; the script drops a dead reference by itself.
            Logger.LogDebug(ex, "The refresh of boulder {BoulderId} was not unregistered", BoulderId);
        }

        self.Dispose();
    }

    /// <inheritdoc/>
    protected override async Task OnParametersSetAsync()
    {
        var asked = (GymId, BoulderId);
        (detail, error, loading) = (null, null, true);
        try
        {
            await ReloadAsync();
            await FollowAsync();
        }
        catch (UnauthorizedAccessException)
        {
            // A suspended account: a missing boulder, as for anybody it is hidden from.
            detail = null;
        }

        // After a change of address the read for the new one says when it is done.
        if (asked == (GymId, BoulderId))
        {
            loading = false;
        }
    }

    /// <inheritdoc/>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
        {
            return;
        }

        self = DotNetObjectReference.Create(this);
        try
        {
            await Js.InvokeVoidAsync("blocwerkOfflineActions.registerRefresh", self);
        }
        catch (Exception ex)
        {
            // Without it a log still arrives; the page shows it after a reload.
            Logger.LogDebug(ex, "The refresh of boulder {BoulderId} was not registered", BoulderId);
        }
    }

    private async Task ReloadAsync()
    {
        var asked = (GymId, BoulderId);
        var found = await Boulders.GetAsync(BoulderId);
        if (asked != (GymId, BoulderId))
        {
            return;
        }

        if (found?.GymId != GymId)
        {
            detail = null;
            return;
        }

        var reader = await CurrentUser.GetCurrentUserAsync();
        var stars = await Feedback.GetRatingAsync(found.Boulder.Id);
        if (asked == (GymId, BoulderId))
        {
            (readerId, reads, rating, detail) = (reader.Id, GradeReader.For(reader), stars, found);
        }
    }

    // As on a wall: whoever reported it is led away from it.
    private void LeaveReported() => Navigation.NavigateTo(SectionHref);

    // Without a log there is no vote on the grade, and none on what it is like.
    private async Task LogDeletedAsync()
    {
        try
        {
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            // The log is deleted; only the page is old.
            Logger.LogWarning(ex, "The page of boulder {BoulderId} could not be read again", BoulderId);
        }

        await (votes?.ReloadAsync() ?? Task.CompletedTask);
    }
}
