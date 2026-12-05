// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;

namespace Blocwerk.Core.Entities;

/// <summary>
/// One confirmed version of a training photo's labels: a frozen zip that never changes. It enters a training export only
/// once an instance administrator approved this very version, and never after it was withdrawn.
/// </summary>
public class TrainingBundle
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ProjectId { get; set; }

    public TrainingProject Project { get; set; } = null!;

    /// <summary>1 for the first confirm, then one up per confirm.</summary>
    public int Version { get; set; }

    /// <summary>The zip in the training store (bare name); empty once withdrawn.</summary>
    [MaxLength(64)]
    public string File { get; set; } = string.Empty;

    /// <summary>SHA-256 of the zip, hex. Stays after withdrawal, so a trainer can drop old copies.</summary>
    [MaxLength(64)]
    public string Hash { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    [MaxLength(40)]
    public string Format { get; set; } = string.Empty;

    public DateTimeOffset ConfirmedAt { get; set; }

    /// <summary>When an administrator let this version into training; null while it waits.</summary>
    public DateTimeOffset? ApprovedAt { get; set; }

    /// <summary>The administrator who approved it. Not a foreign key: it must survive that account.</summary>
    public Guid? ApprovedByUserId { get; set; }

    /// <summary>When an administrator turned it down; it can still be approved later.</summary>
    public DateTimeOffset? RejectedAt { get; set; }

    public DateTimeOffset? WithdrawnAt { get; set; }
}
