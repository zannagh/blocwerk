// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Refresh;

/// <summary>
/// A new wall's first scan goes live without a person's Apply: there is no old hold to lose, and what the review offers can be
/// done on the wall afterwards. Only while the wall is empty and nobody has changed a choice. Tried once: whatever stops it
/// leaves the update in the review, with the usual notification.
/// </summary>
public sealed partial class WallRefreshProcessor
{
    /// <summary>The review step's line of a run that applied by itself.</summary>
    public const string AppliedByItselfDetail = "Applied by itself: the wall was empty. Look over its holds when you like";

    /// <summary>
    /// The summary exactly as Apply reads it when this run may go live by itself; null when a person has to apply it, which
    /// is also the answer whenever anything here fails.
    /// </summary>
    private async Task<RefreshSummary?> FirstScanSummaryAsync(
        WallRefresh refresh, WallRefreshActors actors, RefreshSummary summary, CancellationToken ct)
    {
        try
        {
            // Not recorded: the review already holds a person's choices.
            if (summary.DecisionsRecordedAt is not { } recorded || !await IsFirstScanAsync(refresh, ct))
            {
                return null;
            }

            var matched = await MatchForPreviewAsync(refresh.WallId, actors);
            var promotable = await LoadDecisionsAsync(refresh, actors, matched, ct);
            var fresh = await FreshSummaryAsync(refresh, summary, promotable, ct);

            // Read last: a choice made while the summary was worked out is a person's, so a person applies it.
            var open = await actors.Sessions.GetOpenSessionAsync(refresh.WallId);
            return open is not null && open.Id == refresh.UpdateSessionId && open.UpdatedAt <= recorded
                ? fresh with { AppliedByItself = true }
                : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Wall refresh {RefreshId}: could not go on by itself; a person applies it", refresh.Id);
            return null;
        }
    }

    private async Task<bool> IsFirstScanAsync(WallRefresh refresh, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        return !refresh.FullRevision
            && await db.WallUpdateSessions.AnyAsync(s => s.Id == refresh.UpdateSessionId && s.ScanModelId != null, ct)
            && await WallFirstSetup.IsFirstSetupAsync(db, refresh.WallId);
    }

    /// <summary>Saved as Applying in one step with its summary: a restart from here on goes on applying, and knows it is by itself.</summary>
    private async Task ApplyFirstScanAsync(WallRefresh refresh, WallRefreshActors actors, RefreshSummary summary, CancellationToken ct)
    {
        await SaveAsync(
            refresh,
            r =>
            {
                r.SummaryJson = RefreshTimeline.Write(summary);
                r.ConfirmedDecisionsVersion = summary.DecisionsVersion;
                r.Status = WallRefreshStatus.Applying;
                RefreshTimeline.Set(r, RefreshTimeline.Match, RefreshStepState.Done, RefreshTimeline.MatchDetail(summary));
                RefreshTimeline.Set(r, RefreshTimeline.Review, RefreshStepState.Skipped, AppliedByItselfDetail);
            },
            ct);
        logger.LogInformation("Wall refresh {RefreshId}: the first scan of wall {WallId} goes live by itself", refresh.Id, refresh.WallId);
        await ApplyAsync(refresh, actors, ct);
    }

    private static bool AppliesByItself(WallRefresh refresh) => RefreshTimeline.Summary(refresh)?.AppliedByItself == true;

    /// <summary>Takes the mark off the row: from here on a person applies.</summary>
    private static void HandToAPerson(WallRefresh refresh)
    {
        if (RefreshTimeline.Summary(refresh) is { AppliedByItself: true } summary)
        {
            refresh.SummaryJson = RefreshTimeline.Write(summary with { AppliedByItself = false });
        }
    }

    /// <summary>Told after the row is saved: a crash in between may lose the notice, but never sends it twice.</summary>
    private Task NotifyReviewInsteadAsync(WallRefresh refresh) =>
        push?.NotifyWallUpdateReadyAsync(refresh.WallId, refresh.CreatedByUserId) ?? Task.CompletedTask;

    /// <summary>The run is done and the wall is live: nothing may be read here, a failure would mark the run as failed.</summary>
    private Task NotifyFirstScanLiveAsync(WallRefresh refresh) =>
        push?.NotifyFirstScanLiveAsync(refresh.WallId, refresh.CreatedByUserId) ?? Task.CompletedTask;
}
