// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>
/// A climb a person logged by its grade alone, in a gym or in no gym: no boulder, no wall. It is theirs: nobody else reads it, and it
/// feeds their own activities and rating beside their attempts and imported ascents.
/// </summary>
public class GymAscent
{
    /// <summary>The longest grade label.</summary>
    public const int GradeMaxLength = 16;

    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    [ForeignKey(nameof(UserId))]
    public User User { get; set; } = null!;

    /// <summary>
    /// The gym it was logged in; null once that gym was deleted, the climb stays the person's, and null for one logged
    /// without a gym (<see cref="WithoutGym"/>).
    /// </summary>
    public Guid? GymId { get; set; }

    /// <summary>Logged in no gym at all. Never set together with <see cref="GymId"/>; not set for a climb whose gym was deleted.</summary>
    public bool WithoutGym { get; set; }

    [ForeignKey(nameof(GymId))]
    public Gym? Gym { get; set; }

    /// <summary>The grade as a Font label, scored like a boulder's (<see cref="Helpers.GradeScoring"/>).</summary>
    [MaxLength(GradeMaxLength)]
    public required string Grade { get; set; }

    public AttemptType Type { get; set; }

    public DateTimeOffset LoggedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>The replay key of the write, unique per user: the same key again returns this row.</summary>
    public Guid? ClientRequestId { get; set; }

    /// <summary>The activity this climb was grouped into (see <see cref="Activity"/>).</summary>
    public Guid? ActivityId { get; set; }

    [ForeignKey(nameof(ActivityId))]
    public Activity? Activity { get; set; }
}
