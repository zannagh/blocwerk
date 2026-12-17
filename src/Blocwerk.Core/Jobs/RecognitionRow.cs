// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;

namespace Blocwerk.Core.Jobs;

/// <summary>The few columns of a photo's recognition job the progress read model needs.</summary>
/// <param name="Id">The job.</param>
/// <param name="Kind">The recognition kind's wire name.</param>
/// <param name="WallId">The wall.</param>
/// <param name="CallerKey">The <c>photo:</c> key: jobs sharing it are one photo.</param>
/// <param name="Status">Its status.</param>
/// <param name="Progress">0..1 as the runner reports it.</param>
/// <param name="CreatedAt">When it was queued.</param>
/// <param name="CompletedAt">When it ended.</param>
/// <param name="RunDeadlineAt">The claim time plus the run seconds (kept when the job ended; empty while queued).</param>
/// <param name="RunSeconds">How long a claim may run.</param>
/// <param name="Error">Why it failed or was cancelled.</param>
/// <param name="Stage">Its stage; <see cref="RecognitionQueue.DoneInAppStage"/> when the app did an unserved job's work.</param>
internal sealed record RecognitionRow(
    Guid Id,
    string Kind,
    Guid WallId,
    string CallerKey,
    GpuJobStatus Status,
    double Progress,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? RunDeadlineAt,
    int RunSeconds,
    string? Error,
    string? Stage)
{
    /// <summary>Gets a value indicating whether the job ended unserved and the app then did its work.</summary>
    public bool DoneInApp => Stage == RecognitionQueue.DoneInAppStage && Status is GpuJobStatus.Cancelled or GpuJobStatus.Failed;

    /// <summary>Gets a value indicating whether the job is still to end.</summary>
    public bool IsActive => Status is GpuJobStatus.Queued or GpuJobStatus.Claimed or GpuJobStatus.Running;

    /// <summary>Gets a value indicating whether a runner holds the job.</summary>
    public bool IsHeld => Status is GpuJobStatus.Claimed or GpuJobStatus.Running;

    /// <summary>Gets when the runner claimed it, or null.</summary>
    public DateTimeOffset? ClaimedAt => RunDeadlineAt is { } deadline ? deadline - TimeSpan.FromSeconds(RunSeconds) : null;

    /// <summary>Gets how much of the job is done: 0..1 (an ended job is done whatever came out of it).</summary>
    public double Done => IsActive ? (IsHeld ? Math.Clamp(Progress, 0, 1) : 0) : 1;
}
