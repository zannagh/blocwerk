// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Jobs;

/// <summary>
/// Recognition jobs of a wall's photos (finding holds, tracing their outlines): one item per wall and kind for the batch of
/// photos being worked on, so a new wall reads "2 of 5 photos" and not one row per photo.
/// </summary>
public sealed partial class JobProgressReader
{
    /// <summary>Jobs of one kind created further apart than this are not one batch (an ended group is cut there).</summary>
    internal static readonly TimeSpan BatchGap = TimeSpan.FromMinutes(10);

    private static readonly string[] RecognitionBatchKinds = [RecognitionKinds.DetectHolds, RecognitionKinds.OutlineHolds];

    private static async Task<List<JobProgressItem>> RecognitionItemsAsync(BlocwerkDbContext db, JobProgressReadContext context, CancellationToken ct)
    {
        var walls = context.Walls;
        var scoped = db.RecognitionJobs.AsNoTracking()
            .Where(j => RecognitionBatchKinds.Contains(j.Kind) && (walls == null || walls.Contains(j.WallId)));

        // Running work all, ended work the newest MaxRows: the cap never cuts off a running job.
        var active = await scoped
            .Where(j => j.Status == GpuJobStatus.Queued || j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running)
            .OrderByDescending(j => j.CreatedAt)
            .Take(MaxActiveRows)
            .Select(j => new RecognitionRow(j.Id, j.Kind, j.WallId, j.Status, j.Progress, j.CreatedAt, j.CompletedAt, j.Error))
            .ToListAsync(ct);

        // An active batch also needs the jobs of it that ended before the window started.
        var from = active.Count == 0 ? context.Since : new[] { context.Since, active.Min(r => r.CreatedAt) }.Min();
        var ended = await scoped
            .Where(j => j.Status != GpuJobStatus.Queued && j.Status != GpuJobStatus.Claimed && j.Status != GpuJobStatus.Running && j.CompletedAt >= from)
            .OrderByDescending(j => j.CompletedAt)
            .Take(MaxRows)
            .Select(j => new RecognitionRow(j.Id, j.Kind, j.WallId, j.Status, j.Progress, j.CreatedAt, j.CompletedAt, j.Error))
            .ToListAsync(ct);

        return active.Concat(ended)
            .GroupBy(r => (r.WallId, r.Kind))
            .Select(g => Batch(g.ToList()))
            .OfType<List<RecognitionRow>>()
            .Where(b => b.Any(r => IsActive(r.Status)) || b.Max(r => r.CompletedAt) >= context.Since)
            .Select(b => BatchItem(b, context))
            .ToList();
    }

    /// <summary>
    /// The jobs of the batch in the wall's jobs of one kind: the active ones with the ones ended since the earliest of them was
    /// created; without active ones, the newest group of jobs created within <see cref="BatchGap"/> of each other.
    /// </summary>
    private static List<RecognitionRow>? Batch(List<RecognitionRow> rows)
    {
        var active = rows.Where(r => IsActive(r.Status)).ToList();
        if (active.Count > 0)
        {
            var first = active.Min(r => r.CreatedAt);
            return [.. active, .. rows.Where(r => !IsActive(r.Status) && r.CompletedAt >= first)];
        }

        var group = new List<RecognitionRow>();
        foreach (var row in rows.OrderByDescending(r => r.CreatedAt))
        {
            if (group.Count > 0 && group[^1].CreatedAt - row.CreatedAt > BatchGap)
            {
                break;
            }

            group.Add(row);
        }

        return group.Count == 0 ? null : group;
    }

    private static JobProgressItem BatchItem(List<RecognitionRow> batch, JobProgressReadContext context)
    {
        var kind = JobStageHistory.RecognitionKind(batch[0].Kind)!;
        var total = batch.Count;
        var ended = batch.Count(r => !IsActive(r.Status));
        var done = ended + batch.Where(r => r.Status is GpuJobStatus.Claimed or GpuJobStatus.Running).Sum(r => Math.Clamp(r.Progress, 0, 1));
        var state = BatchState(batch);
        var first = batch.OrderBy(r => r.CreatedAt).First();
        var active = JobStates.IsActive(state);
        var (eta, source) = active ? BatchEta(kind, done, total, first.CreatedAt, context) : (null, null);
        var finding = kind == JobKinds.HoldDetection;
        return new JobProgressItem
        {
            Id = $"{kind}:{first.WallId}:{first.Id}",
            Kind = kind,
            State = state,
            Stage = state == JobStates.Queued ? "queued" : active ? (finding ? "finding-holds" : "tracing-outlines") : "done",
            Detail = string.Create(CultureInfo.InvariantCulture, $"{(finding ? "Finding holds" : "Tracing outlines")}: {ended} of {total} photo{(total == 1 ? string.Empty : "s")}"),
            Percent = JobEta.Percent(done / total),
            Step = ended,
            TotalSteps = total,
            EtaSeconds = eta,
            EtaSource = source,
            StartedAt = first.CreatedAt,
            UpdatedAt = batch.Max(r => r.CompletedAt ?? r.CreatedAt),
            EndedAt = active ? null : batch.Max(r => r.CompletedAt),
            LastError = batch.FirstOrDefault(r => r.Status == GpuJobStatus.Failed)?.Error,
            WallId = first.WallId,
        };
    }

    /// <summary>Running if any job runs, queued if only queued ones are left, else how the ended ones turned out.</summary>
    private static string BatchState(List<RecognitionRow> batch)
    {
        if (batch.Any(r => r.Status is GpuJobStatus.Claimed or GpuJobStatus.Running))
        {
            return JobStates.Running;
        }

        if (batch.Any(r => r.Status == GpuJobStatus.Queued))
        {
            return JobStates.Queued;
        }

        return batch.Any(r => r.Status == GpuJobStatus.Failed) ? JobStates.Failed
            : batch.All(r => r.Status == GpuJobStatus.Cancelled) ? JobStates.Cancelled
            : JobStates.Succeeded;
    }

    /// <summary>
    /// The batch's rate since its first job was created, once measurable; else the usual time of one job times the jobs left.
    /// One worker is assumed (no division by the runners online), so the estimate errs on the long side.
    /// </summary>
    private static (double? Eta, string? Source) BatchEta(string kind, double done, int total, DateTimeOffset createdAt, JobProgressReadContext context)
    {
        var rate = JobProgressReadContext.FromRate(done, total, 0, createdAt, context.Now);
        if (rate.Eta is not null)
        {
            return rate;
        }

        return context.History.Median(kind, JobStageHistory.RecognitionJobStage) is { } median
            ? (Math.Round(median.TotalSeconds * (total - done), 1), JobEtaSources.History)
            : (null, null);
    }

    private static bool IsActive(GpuJobStatus status) =>
        status is GpuJobStatus.Queued or GpuJobStatus.Claimed or GpuJobStatus.Running;

    private sealed record RecognitionRow(Guid Id, string Kind, Guid WallId, GpuJobStatus Status, double Progress, DateTimeOffset CreatedAt, DateTimeOffset? CompletedAt, string? Error);
}
