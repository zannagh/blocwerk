// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Blocwerk.Core.Entities;

/// <summary>
/// A geometry model's textured scan mesh cut into small pieces (<see cref="WallScanFile"/>), for the magnifier. The
/// pieces are in the model's world (mm) and share one texture. At most one per model.
/// </summary>
public class WallScanMesh
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid GeometryModelId { get; set; }

    [ForeignKey(nameof(GeometryModelId))]
    public WallGeometryModel GeometryModel { get; set; } = null!;

    public int TextureWidth { get; set; }

    public int TextureHeight { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
