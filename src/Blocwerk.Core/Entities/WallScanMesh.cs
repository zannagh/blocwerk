// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Blocwerk.Core.Entities;

/// <summary>
/// A geometry model's textured scan mesh cut into small pieces (<see cref="WallScanFile"/>), for the magnifier. The
/// pieces are in the model's world (mm) and share one texture. At most one live per model; one staged by an update
/// (<see cref="UpdateSessionId"/>) waits for it and replaces the live one when the update is applied.
/// </summary>
public class WallScanMesh
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid GeometryModelId { get; set; }

    [ForeignKey(nameof(GeometryModelId))]
    public WallGeometryModel GeometryModel { get; set; } = null!;

    /// <summary>The open update this mesh came with; null once it is live (shown and served).</summary>
    public Guid? UpdateSessionId { get; set; }

    [ForeignKey(nameof(UpdateSessionId))]
    public WallUpdateSession? UpdateSession { get; set; }

    public int TextureWidth { get; set; }

    public int TextureHeight { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
