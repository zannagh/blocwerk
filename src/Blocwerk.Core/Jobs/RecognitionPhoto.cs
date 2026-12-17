// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Jobs;

/// <summary>One photo's recognition jobs of one kind: normally one, several when a later change splits the photo's work.</summary>
/// <param name="Jobs">The jobs sharing the photo's key, at least one.</param>
internal sealed record RecognitionPhoto(IReadOnlyList<RecognitionRow> Jobs)
{
    /// <summary>Gets when the photo's first job was queued.</summary>
    public DateTimeOffset Start => Jobs.Min(j => j.CreatedAt);

    /// <summary>Gets a value indicating whether any job of the photo is still to end (the photo is done when all have ended).</summary>
    public bool IsActive => Jobs.Any(j => j.IsActive);

    /// <summary>Gets how much of the photo is done, 0..1.</summary>
    public double Done => Jobs.Average(j => j.Done);

    /// <summary>Gets when a runner took up the photo's work, or null while nothing of it is held.</summary>
    public DateTimeOffset? ClaimedAt => Jobs.Where(j => j.IsHeld).Min(j => j.ClaimedAt);

    /// <summary>
    /// Gets how the photo ended: succeeded when any of its jobs did or the app did the work of an unserved one, else how its
    /// newest job ended (an in-app run that failed leaves the unserved job as it ended).
    /// </summary>
    public GpuJobStatus Outcome => Jobs.Any(j => j.Status == GpuJobStatus.Succeeded || j.DoneInApp)
        ? GpuJobStatus.Succeeded
        : Jobs.OrderByDescending(j => j.CompletedAt ?? j.CreatedAt).First().Status;

    /// <summary>Gets the error of the photo's newest job.</summary>
    public string? Error => Jobs.OrderByDescending(j => j.CompletedAt ?? j.CreatedAt).First().Error;

    /// <summary>When the photo's work ended, or <paramref name="now"/> while it has not.</summary>
    public DateTimeOffset End(DateTimeOffset now) => IsActive ? now : Jobs.Max(j => j.CompletedAt ?? j.CreatedAt);
}
