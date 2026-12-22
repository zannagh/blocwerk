// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>
/// One person's report of content on a wall, for the wall's admins and the app admins, or of a gym, for the app admins. The reporter is never shown to
/// wall admins. <see cref="Snapshot"/> keeps the reported text, so the report still reads after an edit or a removal.
/// </summary>
public class ContentReport
{
    /// <summary>The longest note a reporter may add.</summary>
    public const int NoteMaxLength = 500;

    /// <summary>The longest snapshot kept of the reported text.</summary>
    public const int SnapshotMaxLength = 1000;

    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Who reported. Shown to app admins only.</summary>
    public Guid ReporterId { get; set; }

    [ForeignKey(nameof(ReporterId))]
    public User Reporter { get; set; } = null!;

    /// <summary>The wall the content is on (for a person: the wall the reporter shares with them); null for a gym.</summary>
    public Guid? WallId { get; set; }

    [ForeignKey(nameof(WallId))]
    public Wall? Wall { get; set; }

    /// <summary>The gym, when the report is about one; null otherwise.</summary>
    public Guid? GymId { get; set; }

    [ForeignKey(nameof(GymId))]
    public Gym? Gym { get; set; }

    public ReportTargetKind TargetKind { get; set; }

    /// <summary>The comment, video, image, boulder or person reported. No foreign key: the target may be removed.</summary>
    public Guid TargetId { get; set; }

    /// <summary>Who wrote or uploaded the content (the person, for a person report); null when nobody is named.</summary>
    public Guid? TargetUserId { get; set; }

    public ReportReason Reason { get; set; }

    [MaxLength(NoteMaxLength)]
    public string? Note { get; set; }

    [MaxLength(SnapshotMaxLength)]
    public string? Snapshot { get; set; }

    /// <summary>
    /// True when the report is about one of the wall's admins (or its owner): only app admins see it then, so the
    /// person reported never reads it. Always true for a gym.
    /// </summary>
    public bool AppAdminsOnly { get; set; }

    public ReportStatus Status { get; set; } = ReportStatus.Open;

    /// <summary>The admin who removed or dismissed it; null while open.</summary>
    public Guid? HandledById { get; set; }

    public DateTimeOffset? HandledAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
