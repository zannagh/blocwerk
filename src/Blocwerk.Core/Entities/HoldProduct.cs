// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;

namespace Blocwerk.Core.Entities;

/// <summary>
/// A hold product (a manufacturer's model, e.g. one hold of a set), shared by every wall: holds on any wall point at it
/// (<see cref="Hold.HoldProductId"/>), so fixing its link or picture fixes it everywhere. Merged, never deleted
/// (<see cref="MergedIntoId"/>), so an undo or a queued edit naming an old id still saves.
/// </summary>
public partial class HoldProduct
{
    public const int NameMaxLength = 96;
    public const int BuyUrlMaxLength = 512;

    private string name = string.Empty;

    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ManufacturerId { get; set; }

    [MaxLength(NameMaxLength)]
    public required string Name
    {
        get => name;
        set => (name, MatchKey) = (value, HoldMatchKey.Of(value));
    }

    /// <summary>The name's match key (<see cref="HoldMatchKey"/>). Unique per manufacturer among unmerged rows.</summary>
    [MaxLength(NameMaxLength)]
    public string MatchKey { get; private set; } = string.Empty;

    /// <summary>Where to buy it: an absolute http(s) address, or null.</summary>
    [MaxLength(BuyUrlMaxLength)]
    public string? BuyUrl { get; set; }

    /// <summary>The product picture, scaled and re-encoded on upload (<see cref="HoldProductImage"/>), or null.</summary>
    public byte[]? Image { get; set; }

    [MaxLength(32)]
    public string? ImageContentType { get; set; }

    /// <summary>SHA-256 of <see cref="Image"/>: the image route's ETag and the documents' cache key.</summary>
    public byte[]? ImageSha256 { get; set; }

    /// <summary>The product this one was merged into, or null for a current one. Never a chain: merges flatten.</summary>
    public Guid? MergedIntoId { get; set; }

    /// <summary>Who created it, or null once that account is gone. The creator may edit it.</summary>
    public Guid? CreatedByUserId { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
