// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>
/// The audit record of a gym: who changed its maintainers or its visibility, and when. Written in the same save as the
/// change. The gym and the people are ids without a foreign key, so an entry outlives them.
/// </summary>
public class GymLogEntry
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid GymId { get; set; }

    /// <summary>Who did it.</summary>
    public Guid ActorId { get; set; }

    /// <summary>Whom it is about: the new owner, or the person whose role changed. Null for hiding and showing.</summary>
    public Guid? SubjectUserId { get; set; }

    public GymLogType Type { get; set; }

    [MaxLength(256)]
    public string? Details { get; set; }

    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
}
