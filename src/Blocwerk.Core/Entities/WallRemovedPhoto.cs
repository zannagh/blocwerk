// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;

namespace Blocwerk.Core.Entities;

/// <summary>
/// The hash of a wall photo somebody had removed. Kept for good, and only the hash: a device that comes back after months
/// is told by it which saved copy to delete, and the sweep deletes a scaled copy that was written during the removal.
/// </summary>
public class WallRemovedPhoto
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid WallId { get; set; }

    /// <summary>SHA-256 of the removed photo's bytes.</summary>
    public required byte[] PhotoSha256 { get; set; }

    public DateTimeOffset RemovedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Who removed it. Not a foreign key: a deleted account keeps its nameless row, as for every other record.</summary>
    public Guid RemovedByUserId { get; set; }
}
