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

    /// <summary>Gets when a runner first took up a job of the batch (also from jobs that ended), or null.</summary>
    public DateTimeOffset? FirstClaim => Rows.Min(j => j.ClaimedAt);

    /// <summary>
    /// Running when a runner holds a job, queued when only waiting ones are left; ended: failed when some photo failed
    /// (<see cref="RecognitionPhoto.Outcome"/>), cancelled when some photo's work was cancelled and none failed, else succeeded.
    /// </summary>
    public string State()
    {
        if (Rows.Any(j => j.IsHeld))
        {
            return JobStates.Running;
        }

        if (IsActive)
        {
            return JobStates.Queued;
        }

        return Photos.Any(p => p.Outcome == GpuJobStatus.Failed) ? JobStates.Failed
            : Photos.Any(p => p.Outcome == GpuJobStatus.Cancelled) ? JobStates.Cancelled
            : JobStates.Succeeded;
    }

    /// <summary>The error of the newest photo that failed (else was cancelled), or null.</summary>
    public string? Error() =>
        Photos.Where(p => !p.IsActive && p.Outcome is GpuJobStatus.Failed or GpuJobStatus.Cancelled && p.Error is not null)
            .OrderBy(p => p.Outcome == GpuJobStatus.Failed ? 0 : 1)
            .ThenByDescending(p => p.End(DateTimeOffset.MaxValue))
            .Select(p => p.Error)
            .FirstOrDefault();
}
