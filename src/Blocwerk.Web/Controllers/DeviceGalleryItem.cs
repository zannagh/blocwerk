// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Controllers;

/// <summary>One gallery tile as the web shows it.</summary>
/// <param name="Id">The uploaded image's id, the wall's id (current photo) or the reset's id (earlier photo).</param>
/// <param name="Source"><c>Uploaded</c> ("Snapshot"), <c>WallPhoto</c> ("Current photo") or <c>ResetPhoto</c> ("Earlier photo").</param>
/// <param name="Label">The web's tile label for the source.</param>
/// <param name="ContentType">The stored image's MIME type.</param>
/// <param name="SizeBytes">The stored image's size.</param>
/// <param name="Caption">The upload's caption, or the generated label of a wall or reset photo.</param>
/// <param name="CapturedAt">When the photo was taken; the gallery's sort key.</param>
/// <param name="Sha">The content hash; null until the bytes are hashed.</param>
/// <param name="Url">The asset route for the bytes (append <c>/{width}</c> for a rendition); null without a hash.</param>
public sealed record DeviceGalleryItem(
    Guid Id,
    string Source,
    string Label,
    string ContentType,
    long SizeBytes,
    string? Caption,
    DateTimeOffset CapturedAt,
    string? Sha,
    string? Url)
{
    /// <summary>The tile for one service item.</summary>
    public static DeviceGalleryItem From(WallGalleryItem item) =>
        new(
            item.Id,
            item.Source.ToString(),
            LabelOf(item.Source),
            item.ContentType,
            item.SizeBytes,
            item.Caption,
            item.CapturedAt,
            item.Sha,
            AssetUrls.Hashed(item.WallId, item.Sha));

    /// <summary>The web gallery's label (<c>WallGalleryPanel.SourceLabel</c>).</summary>
    public static string LabelOf(WallGallerySource source) => source switch
    {
        WallGallerySource.Uploaded => "Snapshot",
        WallGallerySource.WallPhoto => "Current photo",
        _ => "Earlier photo",
    };
}
