// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;

namespace Blocwerk.Core.Demo;

/// <summary>
/// The wall and panel photos a demo copy takes over, cleaned again on the way: uploads are sanitized when they arrive,
/// but older ones may still carry EXIF with a location or a camera, so every copied photo goes through
/// <see cref="StoredPhotoSanitizer"/> (orientation and colour profile kept, pixels untouched). A photo the sanitizer
/// finds damaged is not copied at all, and neither is one in a format it does not clean (anything but JPEG, PNG and
/// WebP), as the sanitizer hands those back unchanged. The save stamps the hash of the clean bytes, so the demo's photo is
/// found by it.
/// </summary>
internal static class DemoPhotos
{
    /// <summary>The bytes the demo stores for <paramref name="photo"/>, or null when there is none to copy.</summary>
    /// <param name="photo">A stored photo of the source wall.</param>
    /// <returns>The cleaned photo, or null for none, a format that is not cleaned, or a damaged one.</returns>
    public static byte[]? Clean(byte[]? photo)
    {
        if (photo is null || !ImageMetadataStripper.CanStrip(photo))
        {
            return null;
        }

        try
        {
            return StoredPhotoSanitizer.Sanitize(photo);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
