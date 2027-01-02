// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;

namespace Blocwerk.Core.Entities;

/// <summary>
/// The 3D shape of a product, or of one hold of its set: one for everybody (<see cref="WallId"/> null), plus one per
/// wall. The model itself is a file on disk; the row says which and what it is. A wall's own shape waits in the queue of
/// wall changes while <see cref="InQueue"/>.
/// </summary>
public class HoldProductModel
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ProductId { get; set; }

    /// <summary>The hold of the set; <see cref="Guid.Empty"/> for a product that is not a set.</summary>
    public Guid SetMemberId { get; set; }

    public Guid? WallId { get; set; }

    [MaxLength(64)]
    public string FileName { get; set; } = string.Empty;

    /// <summary>SHA-256 of the file.</summary>
    public byte[] Sha256 { get; set; } = [];

    public int Bytes { get; set; }

    /// <summary>
    /// "Same coordinates as before": kept while a replacing shape stands where this one did, and the same for the same
    /// file. A hold's turn counts only on the frame it was set on.
    /// </summary>
    public Guid FrameId { get; set; }

    /// <summary>How the shape is gripped, or null when nobody has said.</summary>
    public List<ShapeGrip>? Grips { get; set; }

    public Guid? ChangedByUserId { get; set; }

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public bool InQueue { get; set; }

    /// <summary>Counted up on every write: an admin decides only about the shape they looked at.</summary>
    public int Version { get; set; }
}
