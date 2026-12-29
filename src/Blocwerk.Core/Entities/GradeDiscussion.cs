// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Blocwerk.Core.Entities;

/// <summary>
/// One round of disagreement about a boulder's grade, with its own discussion (<see cref="GradeDiscussionMessage"/>). It opens
/// with the first vote against the set grade and closes when the setters decide, the grade is changed in the form, or the
/// last disagreeing vote is taken back. A new disagreement afterwards is a new row: the old discussion stays as history. Only
/// where a round ended without a decision (<see cref="Decided"/> false) and the same grade is disputed again does the new round
/// show its messages above its own.
/// </summary>
public class GradeDiscussion
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid BoulderId { get; set; }

    [ForeignKey(nameof(BoulderId))]
    public Boulder Boulder { get; set; } = null!;

    /// <summary>The graded number of laps it is about; 1 except on a circuit.</summary>
    public int Lap { get; set; } = 1;

    /// <summary>The set grade when it opened; null when the boulder had none.</summary>
    [MaxLength(16)]
    public string? SetGrade { get; set; }

    public DateTimeOffset OpenedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>When it closed; null while it is open.</summary>
    public DateTimeOffset? ResolvedAt { get; set; }

    /// <summary>The set grade after it closed: the kept or the new one.</summary>
    [MaxLength(16)]
    public string? ResolvedGrade { get; set; }

    /// <summary>
    /// Whether the round ended by a decision (the setters decided, or the grade was changed in the form). False for one that
    /// lapsed: a vote taken back or a voter gone. Rounds from before this was kept count as decided.
    /// </summary>
    public bool Decided { get; set; }

    public List<GradeDiscussionMessage> Messages { get; set; } = [];
}
