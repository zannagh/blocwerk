// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Blocwerk.Core.Entities;

/// <summary>
/// What a person last filtered a gym's map by: one row per person and gym, read and changed by that person only. A row
/// with nothing in it is not kept.
/// </summary>
public class GymMapFilterMemory
{
    /// <summary>The longest <see cref="Colors"/>.</summary>
    public const int ColorsMaxLength = 200;

    /// <summary>The longest <see cref="From"/> and <see cref="To"/>: room for "level:" and an id.</summary>
    public const int GradeMaxLength = 48;

    /// <summary>The longest <see cref="Like"/>.</summary>
    public const int LikeMaxLength = 64;

    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    [ForeignKey(nameof(UserId))]
    public User User { get; set; } = null!;

    public Guid GymId { get; set; }

    [ForeignKey(nameof(GymId))]
    public Gym Gym { get; set; } = null!;

    /// <summary>The colour keys, comma-joined; empty for none.</summary>
    [MaxLength(ColorsMaxLength)]
    public string Colors { get; set; } = string.Empty;

    /// <summary>The easiest grade, when set.</summary>
    [MaxLength(GradeMaxLength)]
    public string? From { get; set; }

    /// <summary>The hardest grade, when set.</summary>
    [MaxLength(GradeMaxLength)]
    public string? To { get; set; }

    /// <summary>The style slug the boulders are like, when set.</summary>
    [MaxLength(LikeMaxLength)]
    public string? Like { get; set; }

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
