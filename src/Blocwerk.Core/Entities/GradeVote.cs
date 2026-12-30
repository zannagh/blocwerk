// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Blocwerk.Core.Entities;

/// <summary>
/// What a boulder felt like to one climber, "felt right" included: one row per person, boulder and graded number of laps.
/// The setters' grade is never a row, it is the boulder's grade. Which votes count is <see cref="Grades.GradeVoteQuery"/>'s
/// rule, not a matter of deleting rows.
/// </summary>
public class GradeVote
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid BoulderId { get; set; }

    [ForeignKey(nameof(BoulderId))]
    public Boulder Boulder { get; set; } = null!;

    public Guid UserId { get; set; }

    [ForeignKey(nameof(UserId))]
    public User User { get; set; } = null!;

    /// <summary>The graded number of laps the vote is about; 1 except on a circuit.</summary>
    public int Lap { get; set; } = 1;

    /// <summary>What it felt like, a Font grade. For a vote in a level what that means: the set grade where it agrees, else what the level counts as.</summary>
    [Required]
    [MaxLength(16)]
    public required string Grade { get; set; }

    /// <summary>The gym's own level the vote was given in; null for one given by grade.</summary>
    public Guid? LevelId { get; set; }

    /// <summary>The set grade the vote was cast on; null when the boulder had none. Another set grade closes the vote.</summary>
    [MaxLength(16)]
    public string? Against { get; set; }

    /// <summary>The setters have decided since. Voting again opens it.</summary>
    public bool Settled { get; set; }

    /// <summary>Made from a grade proposal of the time before votes, so it counts without a log.</summary>
    public bool FromProposal { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
