// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Recognition.Remote;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Jobs;

/// <summary>
/// Recognition jobs of a new wall's photos (finding holds, tracing their outlines): one item per wall and kind for the batch
/// of photos being worked on, so a new wall reads "2 of 5 photos" and not one row per photo. Only jobs keyed to a photo
/// (<see cref="RecognitionPhotoScope"/>) count: a hold search, a capture's follow-up or an editor's tap is not a photo of a
/// new wall.
/// </summary>
public sealed partial class JobProgressReader
{
    /// <summary>Photo jobs still waiting or running after this long are ignored (the sweeps should have ended them).</summary>
    internal static readonly TimeSpan StaleActiveAfter = TimeSpan.FromHours(2);

    private static readonly string[] RecognitionBatchKinds = [RecognitionKinds.DetectHolds, RecognitionKinds.OutlineHolds];

    private static async Task<List<JobProgressItem>> RecognitionItemsAsync(BlocwerkDbContext db, JobProgressReadContext context, CancellationToken ct)
    {
        var walls = context.Walls;
        var scoped = db.RecognitionJobs.AsNoTracking()
            .Where(j => (walls == null || walls.Contains(j.WallId)) && RecognitionBatchKinds.Contains(j.Kind)
                        && j.CallerKey != null && j.CallerKey.StartsWith(RecognitionPhotoScope.Prefix));
        var fresh = context.Now - StaleActiveAfter;

        // Running work all, ended work the newest rows: the cap never cuts off a running job.
        var active = await Project(scoped
                .Where(j => (j.Status == GpuJobStatus.Queued || j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running)
                            && j.CreatedAt >= fresh)
                .OrderByDescending(j => j.CreatedAt)
                .Take(MaxActiveRows))
            .ToListAsync(ct);

        // An active batch also needs the photos before it that ended (they may have ended before the window began).
        // A long sequential onboarding keeps its early photos in the batch (and so its count and id) however short the window.
        var from = (active.Count == 0 ? context.Since : new[] { context.Since, active.Min(r => r.CreatedAt) }.Min()) - StaleActiveAfter;
        var ended = await Project(scoped
                .Where(j => j.Status != GpuJobStatus.Queued && j.Status != GpuJobStatus.Claimed && j.Status != GpuJobStatus.Running
                            && j.CompletedAt >= from)
                .OrderByDescending(j => j.CompletedAt)
                .Take(MaxActiveRows))
            .ToListAsync(ct);

        var batches = active.Concat(ended)
            .GroupBy(r => (r.WallId, r.Kind))
            .Select(g => RecognitionBatch.Newest(g.Key.Kind, g.GroupBy(r => r.CallerKey).Select(p => new RecognitionPhoto(p.ToList())), context.Now))
            .Where(b => b.IsActive || b.Rows.Max(r => r.CompletedAt) >= context.Since)
            .ToList();

        // The cap counts batches, after grouping.
        return batches.Where(b => b.IsActive)
            .Concat(batches.Where(b => !b.IsActive).OrderByDescending(b => b.Rows.Max(r => r.CompletedAt)).Take(MaxRows))
            .Select(b => BatchItem(b, context))
            .ToList();
    }

    private static IQueryable<RecognitionRow> Project(IQueryable<RecognitionJob> jobs) =>
        jobs.Select(j => new RecognitionRow(
            j.Id, j.Kind, j.WallId, j.CallerKey!, j.Status, j.Progress, j.CreatedAt, j.CompletedAt, j.RunDeadlineAt, j.RunSeconds, j.Error, j.Stage));

    private static JobProgressItem BatchItem(RecognitionBatch batch, JobProgressReadContext context)
    {
        var kind = JobStageHistory.RecognitionKind(batch.Kind)!;
        var state = batch.State();
        var active = JobStates.IsActive(state);
        var (eta, source) = active ? BatchEta(kind, batch, context) : (null, null);
        var finding = kind == JobKinds.HoldDetection;
        var first = batch.First;
        return new JobProgressItem
        {
            Id = $"{kind}:{first.WallId}:{first.Id}",
            Kind = kind,
            State = state,
            Stage = state == JobStates.Queued ? "queued" : active ? (finding ? "finding-holds" : "tracing-outlines") : "done",
            Detail = string.Create(
                CultureInfo.InvariantCulture,
                $"{(finding ? "Finding holds" : "Tracing outlines")}: {batch.Ended} of {batch.Total} photo{(batch.Total == 1 ? string.Empty : "s")}"),
            Percent = JobEta.Percent(batch.Done / batch.Total),
            Step = batch.Ended,
            TotalSteps = batch.Total,
            EtaSeconds = eta,
            EtaSource = source,
            StartedAt = batch.Start,
            UpdatedAt = batch.Rows.Max(r => r.CompletedAt ?? r.CreatedAt),
            EndedAt = active ? null : batch.Rows.Max(r => r.CompletedAt),
            LastError = batch.Error(),
            WallId = first.WallId,
        };
    }

    /// <summary>
    /// Nothing while no runner holds a job of the batch (queued, or the runner is away). Then the batch's rate once a photo
    /// has ended or half of one is done; else the usual service time of a photo times the photos left, less what the running
    /// ones have run already (never below zero), and none when the batch took longer already than that times its photos.
    /// One worker is assumed (no division by the runners online), so the estimate errs on the long side.
    /// </summary>
    private static (double? Eta, string? Source) BatchEta(string kind, RecognitionBatch batch, JobProgressReadContext context)
    {
        if (!batch.AnyHeld)
        {
            return (null, null);
        }

        if (batch.Ended >= 1 || batch.Done >= 0.5)
        {
            var rate = JobProgressReadContext.FromRate(batch.Done, batch.Total, 0, batch.FirstClaim ?? batch.Start, context.Now);
            if (rate.Eta is not null)
            {
                return rate;
            }
        }

        if (context.History.Median(kind, JobStageHistory.RecognitionJobStage) is not { } median
            || batch.FirstClaim is not { } firstClaim
            || context.Now - firstClaim > median * batch.Total)
        {
            return (null, null);
        }

        // Each running photo takes off at most one median (with several runners one batch has several running at once).
        var running = batch.Photos.Sum(p =>
            p.ClaimedAt is { } claimed ? Math.Clamp((context.Now - claimed).TotalSeconds, 0, median.TotalSeconds) : 0);
        var left = median.TotalSeconds * (batch.Total - batch.Ended) - running;
        return (Math.Round(Math.Max(0, left), 1), JobEtaSources.History);
    }
}
