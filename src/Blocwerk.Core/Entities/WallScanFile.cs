// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Blocwerk.Core.Entities;

/// <summary>One stored file of a <see cref="WallScanZoom"/> or of a <see cref="WallScanMesh"/> (exactly one is set).</summary>
public class WallScanFile
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public WallScanFileKind Kind { get; set; }

    public Guid? ZoomId { get; set; }

    [ForeignKey(nameof(ZoomId))]
    public WallScanZoom? Zoom { get; set; }

    public Guid? MeshId { get; set; }

    [ForeignKey(nameof(MeshId))]
    public WallScanMesh? Mesh { get; set; }

    /// <summary>A tile's level (1, 2 or 4 tile pixels per photo pixel); 0 for a mesh file.</summary>
    public int Level { get; set; }

    /// <summary>A tile's column; a mesh piece's number.</summary>
    public int Col { get; set; }

    /// <summary>A tile's row; 0 for a mesh file.</summary>
    public int Row { get; set; }

    /// <summary>A mesh piece's box as [minX, minY, minZ, maxX, maxY, maxZ] (mm, JSON); null otherwise.</summary>
    [MaxLength(256)]
    public string? BoxJson { get; set; }

    /// <summary>Stored name under the capture file store (a bare file name).</summary>
    [MaxLength(128)]
    public required string StoredPath { get; set; }

    [MaxLength(64)]
    public required string ContentType { get; set; }

    public long SizeBytes { get; set; }

    /// <summary>SHA-256 of the file, set by the writer; null after a mismatch until the backfill hashes it again.</summary>
    public byte[]? Sha256 { get; set; }
}
