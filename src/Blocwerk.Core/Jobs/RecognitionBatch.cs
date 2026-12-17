// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Jobs;

/// <summary>The photos of one wall and kind that were worked on together: what the progress API reports as one job.</summary>
/// <param name="Kind">The recognition kind's wire name.</param>
/// <param name="Photos">The photos, oldest first, at least one.</param>
internal sealed record RecognitionBatch(string Kind, IReadOnlyList<RecognitionPhoto> Photos)
{
    /// <summary>Jobs created further apart than this (from the end of the work before, running work bridging) are not one batch.</summary>
    internal static readonly TimeSpan Gap = TimeSpan.FromMinutes(10);

    /// <summary>Gets the photos in the batch.</summary>
    public int Total => Photos.Count;

    /// <summary>Gets how many photos are done (all their jobs ended).</summary>
    public int Ended => Photos.Count(p => !p.IsActive);

    /// <summary>Gets the photos done, a photo being worked on by its fraction.</summary>
    public double Done => Photos.Sum(p => p.Done);

    /// <summary>Gets a value indicating whether any photo is still to end.</summary>
    public bool IsActive => Photos.Any(p => p.IsActive);

    /// <summary>Gets a value indicating whether a runner holds any job of the batch.</summary>
    public bool AnyHeld => Rows.Any(j => j.IsHeld);

    /// <summary>Gets when the first job was queued.</summary>
    public DateTimeOffset Start => Photos.Min(p => p.Start);

    /// <summary>Gets the first job queued: the batch's stable id.</summary>
    public RecognitionRow First => Rows.OrderBy(j => j.CreatedAt).ThenBy(j => j.Id).First();

    /// <summary>Gets every job of the batch.</summary>
    public IEnumerable<RecognitionRow> Rows => Photos.SelectMany(p => p.Jobs);

    /// <summary>
    /// The newest group of <paramref name="photos"/> (one wall and kind): sorted by when they were queued and cut where
    /// one was queued more than <see cref="Gap"/> after the work before had ended; work still going bridges any gap.
    /// </summary>
    public static RecognitionBatch Newest(string kind, IEnumerable<RecognitionPhoto> photos, DateTimeOffset now)
    {
        var group = new List<RecognitionPhoto>();
        DateTimeOffset? end = null;
        foreach (var photo in photos.OrderBy(p => p.Start).ThenBy(p => p.Jobs[0].Id))
        {
            if (end is { } before && photo.Start - before > Gap)
            {
                group.Clear();
                end = null;
            }

            group.Add(photo);
            var photoEnd = photo.End(now);
            end = end is { } latest && latest > photoEnd ? latest : photoEnd;
        }

        return new RecognitionBatch(kind, group);
    }

    /// <summary>
    /// Running when a runner holds a job, queued when only waiting ones are left; ended: failed when a job failed, cancelled
    /// when one was cancelled and no job succeeded after it (the work was dropped, not done again), else succeeded.
    /// </summary>
    public string State()
    {
        var rows = Rows.ToList();
        if (rows.Any(j => j.IsHeld))
        {
            return JobStates.Running;
        }

        if (rows.Any(j => j.IsActive))
        {
            return JobStates.Queued;
        }

        if (rows.Any(j => j.Status == GpuJobStatus.Failed))
        {
            return JobStates.Failed;
        }

        var lastSuccess = rows.Where(j => j.Status == GpuJobStatus.Succeeded).Max(j => j.CompletedAt);
        return rows.Any(j => j.Status == GpuJobStatus.Cancelled && (lastSuccess is null || j.CompletedAt > lastSuccess))
            ? JobStates.Cancelled
            : JobStates.Succeeded;
    }

    /// <summary>The error of the newest failed (else cancelled) job, or null.</summary>
    public string? Error() =>
        Rows.Where(j => j.Status is GpuJobStatus.Failed or GpuJobStatus.Cancelled && j.Error is not null)
            .OrderBy(j => j.Status == GpuJobStatus.Failed ? 0 : 1)
            .ThenByDescending(j => j.CompletedAt)
            .Select(j => j.Error)
            .FirstOrDefault();
}
