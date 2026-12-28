// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Blocwerk.Core.Entities;

/// <summary>One message in the discussion of a <see cref="GradeDiscussion"/>, like a <see cref="BoulderComment"/> but apart from them.</summary>
public class GradeDiscussionMessage
{
    /// <summary>The longest message.</summary>
    public const int MaxLength = 1024;

    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid DiscussionId { get; set; }

    [ForeignKey(nameof(DiscussionId))]
    public GradeDiscussion Discussion { get; set; } = null!;

    /// <summary>The discussion's boulder, kept here too: a gym section's write guard finds the section by it.</summary>
    public Guid BoulderId { get; set; }

    public Guid UserId { get; set; }

    [ForeignKey(nameof(UserId))]
    public User User { get; set; } = null!;

    [Required]
    [MaxLength(MaxLength)]
    public required string Text { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Client-generated key, so that a replay from the offline queue does not post twice.</summary>
    public Guid? ClientRequestId { get; set; }
}
