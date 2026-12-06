// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Blocwerk.Core.Entities;

/// <summary>
/// The scan imagery of one panel photo: tiles rendered from that photo's own camera (<see cref="WallScanFile"/>), shown
/// over it when the viewer zooms in. Counts only while the panel still shows the photo it was made for
/// (<see cref="PhotoSha256"/>) or a crop of it (<see cref="WallPanelCrop.OriginalPhotoSha256"/>, shown through the crop
/// rectangle), so a replaced photo falls back to the plain viewer by itself.
/// </summary>
public class WallScanZoom
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid PanelId { get; set; }

    [ForeignKey(nameof(PanelId))]
    public WallPanel Panel { get; set; } = null!;

    /// <summary>SHA-256 of the photo the tiles were rendered for.</summary>
    public required byte[] PhotoSha256 { get; set; }

    /// <summary>The model whose world <see cref="CameraJson"/> is in; null once that model is gone.</summary>
    public Guid? GeometryModelId { get; set; }

    [ForeignKey(nameof(GeometryModelId))]
    public WallGeometryModel? GeometryModel { get; set; }

    /// <summary>The photo's width in pixels.</summary>
    public int Width { get; set; }

    /// <summary>The photo's height in pixels.</summary>
    public int Height { get; set; }

    /// <summary>A full tile's width and height in pixels.</summary>
    public int TileSize { get; set; }

    /// <summary>The zoom at which the tiles start to show.</summary>
    public double FadeFrom { get; set; }

    /// <summary>The zoom at which the tiles show fully.</summary>
    public double FadeTo { get; set; }

    /// <summary>The photo's camera (<c>ScanViewCamera</c>), wall-model mm; null when unknown.</summary>
    public string? CameraJson { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
