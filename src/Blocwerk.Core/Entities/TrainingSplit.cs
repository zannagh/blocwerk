// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;

namespace Blocwerk.Core.Entities;

/// <summary>
/// The split (train, val or test) a training photo was given at its first export. Kept for good, so a photo never moves
/// between splits; similar photos share one.
/// </summary>
public class TrainingSplit
{
    [Key]
    public Guid ProjectId { get; set; }

    [MaxLength(8)]
    public string Split { get; set; } = string.Empty;

    /// <summary>The group key the photo had when it was assigned (the smallest similarity hash in its group).</summary>
    [MaxLength(16)]
    public string Group { get; set; } = string.Empty;

    public DateTimeOffset AssignedAt { get; set; }
}
