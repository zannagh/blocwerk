// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Blocwerk.Core.Entities;

/// <summary>
/// What a confirmed wall update changed, kept so it can be undone: boulder flags, boulder holds and hold links before and
/// after it. Written by the promote. An update from before this table existed has no row and cannot be undone.
/// </summary>
public class WallUpdateRecord
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid WallId { get; set; }

    [ForeignKey(nameof(WallId))]
    public Wall Wall { get; set; } = null!;

    public Guid? SessionId { get; set; }

    public int FromGeneration { get; set; }

    public int ToGeneration { get; set; }

    /// <summary>When the update began (its session or run), for telling which 3D models show the undone wall.</summary>
    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset AppliedAt { get; set; } = DateTimeOffset.UtcNow;

    public Guid? AppliedByUserId { get; set; }

    /// <summary>The active 3D model when the update was confirmed; the old holds are placed on it.</summary>
    public Guid? ModelId { get; set; }

    /// <summary>The wall before the update (<see cref="WallUndo.WallState"/>), as JSON.</summary>
    public string BeforeJson { get; set; } = "{}";

    /// <summary>The wall right after the update; null when that could not be written, and then there is no undo.</summary>
    public string? AfterJson { get; set; }

    /// <summary>Set once, by the one undo that wins.</summary>
    [ConcurrencyCheck]
    public DateTimeOffset? UndoneAt { get; set; }

    public Guid? UndoneByUserId { get; set; }

    public int? UndoneToGeneration { get; set; }

    /// <summary>What the undo did, in numbers, as JSON.</summary>
    public string? UndoSummaryJson { get; set; }
}
