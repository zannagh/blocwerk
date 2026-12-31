// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;

namespace Blocwerk.Core.Entities;

/// <summary>
/// A wall's own version of a shared product: only the fields named in <see cref="Changed"/> replace the shared ones on
/// that wall, so a later correction of the shared product still arrives for the others. Not a second product. While
/// <see cref="InQueue"/>, app admins are asked to take it over or decline it.
/// </summary>
public class WallHoldProduct
{
    /// <summary>Its own key, as every row with a stored picture has one (the hash backfill walks by it).</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid WallId { get; set; }

    public Guid ProductId { get; set; }

    public WallProductFields Changed { get; set; }

    [MaxLength(HoldProduct.NameMaxLength)]
    public string? Name { get; set; }

    [MaxLength(HoldProduct.BuyUrlMaxLength)]
    public string? BuyUrl { get; set; }

    public byte[]? Image { get; set; }

    [MaxLength(32)]
    public string? ImageContentType { get; set; }

    /// <summary>SHA-256 of <see cref="Image"/>, stamped on save.</summary>
    public byte[]? ImageSha256 { get; set; }

    public HoldMounts Mounts { get; set; }

    public List<HoldSetMember>? SetMembers { get; set; }

    public List<HoldPrice>? Prices { get; set; }

    public Guid? ChangedByUserId { get; set; }

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public bool InQueue { get; set; }

    /// <summary>Counted up on every write: an admin decides only about the version they looked at.</summary>
    public int Version { get; set; }
}
