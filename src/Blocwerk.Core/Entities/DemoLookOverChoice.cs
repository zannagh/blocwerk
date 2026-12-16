// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>
/// One decision of the app admin's look-over of a demo wall: a copied name to show under another name, or a copied
/// photo to replace or leave out. Keyed by what the source shows (the name's text, the photo's hash), so every later
/// refresh applies it again for as long as the source shows the same, and a new name or photo comes up unlooked-at.
/// Removed with the demo wall.
/// </summary>
public class DemoLookOverChoice
{
    /// <summary>The longest key: a name of any copied kind, or a photo hash in hex.</summary>
    public const int OriginalMaxLength = 256;

    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>The demo wall.</summary>
    public Guid DemoWallId { get; set; }

    public DemoLookOverKind Kind { get; set; }

    /// <summary>The name as the source shows it, or the hex SHA-256 of the source photo.</summary>
    [MaxLength(OriginalMaxLength)]
    public required string Original { get; set; }

    /// <summary>For a name: what the demo shows instead.</summary>
    [MaxLength(OriginalMaxLength)]
    public string? Replacement { get; set; }

    /// <summary>For a photo: what the demo shows instead.</summary>
    public DemoPhotoChoice Photo { get; set; }

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
