// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Blocwerk.Core.Entities;

/// <summary>
/// A geometry model's textured scan mesh cut into small pieces (<see cref="WallScanFile"/>), for the magnifier. The
/// pieces are in the model's world (mm) and share one texture. A model keeps every version a scan update brought
/// (<see cref="UpdateSessionId"/>); the live one is <c>ScanViewLiveMesh</c>'s: the newest whose update was applied and
/// not undone, so undoing an update shows the mesh before it again.
/// </summary>
public class WallScanMesh
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid GeometryModelId { get; set; }

    [ForeignKey(nameof(GeometryModelId))]
    public WallGeometryModel GeometryModel { get; set; } = null!;

    /// <summary>The update this mesh came with; it counts only once that update is applied and while it is not undone.
    /// Null for a mesh stored outside an update, which counts as it is.</summary>
    public Guid? UpdateSessionId { get; set; }

    [ForeignKey(nameof(UpdateSessionId))]
    public WallUpdateSession? UpdateSession { get; set; }

    public int TextureWidth { get; set; }

    public int TextureHeight { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
