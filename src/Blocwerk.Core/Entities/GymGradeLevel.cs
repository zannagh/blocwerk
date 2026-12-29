// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Blocwerk.Core.Entities;

/// <summary>
/// One of a gym's own grades: a name, a range of Font grades and the grade a boulder that only has the level counts as. It
/// stands beside <see cref="Boulder.Grade"/>, which stays the grade that counts. A level a boulder has is never deleted,
/// only retired: no longer offered.
/// </summary>
public class GymGradeLevel
{
    /// <summary>The longest name.</summary>
    public const int NameMaxLength = 8;

    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid GymId { get; set; }

    [ForeignKey(nameof(GymId))]
    public Gym? Gym { get; set; }

    /// <summary>The place among the gym's levels, the easiest first.</summary>
    public int Position { get; set; }

    [Required]
    [MaxLength(NameMaxLength)]
    public required string Name { get; set; }

    /// <summary>The easiest grade of the range, a whole Font grade.</summary>
    [Required]
    [MaxLength(16)]
    public required string From { get; set; }

    /// <summary>The hardest grade of the range; null for the top level when it is open to the top.</summary>
    [MaxLength(16)]
    public string? To { get; set; }

    /// <summary>The grade a boulder with only this level counts as.</summary>
    [Required]
    [MaxLength(16)]
    public required string CountsAs { get; set; }

    /// <summary>No longer offered; boulders that have it keep it.</summary>
    public bool IsRetired { get; set; }
}
