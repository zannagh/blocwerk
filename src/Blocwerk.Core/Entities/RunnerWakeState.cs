// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Blocwerk.Core.Entities;

/// <summary>
/// The installation's one wake of its scan computer (<c>HttpRunnerWaker</c>): what it asked for, whether the computer came
/// up, and its cool-down after a failed wake. One row (<see cref="SingletonId"/>), so a wake survives a restart and only a
/// wake this server stored is ever released.
/// </summary>
public class RunnerWakeState
{
    /// <summary>The key of the only row.</summary>
    public const int SingletonId = 1;

    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int Id { get; set; } = SingletonId;

    /// <summary>The wake in progress or last made; null when none was made since the last failure.</summary>
    public Guid? RequestId { get; set; }

    /// <summary>When the wake was decided.</summary>
    public DateTimeOffset? RequestedAt { get; set; }

    /// <summary>The job kind the wake is for (its wire name), sent again with each try.</summary>
    [MaxLength(64)]
    public string? Reason { get; set; }

    /// <summary>When the hook accepted the wake (a 2xx); the boot time counts from here.</summary>
    public DateTimeOffset? AcceptedAt { get; set; }

    /// <summary>When an able runner first called after the wake: the wake brought it up, so it is released later.</summary>
    public DateTimeOffset? RunnerSeenAt { get; set; }

    /// <summary>Since when the woken runner has had nothing to do, or null while it has.</summary>
    public DateTimeOffset? IdleSince { get; set; }

    /// <summary>When the release was sent (or given up); the wake is finished.</summary>
    public DateTimeOffset? ReleasedAt { get; set; }

    /// <summary>Tries made of the pending call (the wake before it was accepted, or the release).</summary>
    public int Calls { get; set; }

    /// <summary>When the pending call is tried again, or null when no call is pending.</summary>
    public DateTimeOffset? NextCallAt { get; set; }

    /// <summary>Failed wakes in a row; a successful one resets it.</summary>
    public int Failures { get; set; }

    /// <summary>When the last wake failed.</summary>
    public DateTimeOffset? FailedAt { get; set; }

    /// <summary>No new wake before this, after a failed one.</summary>
    public DateTimeOffset? CooldownUntil { get; set; }
}
