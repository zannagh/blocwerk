// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;

namespace Blocwerk.Core.Services;

/// <summary>The preview picture a device sends along with a clip.</summary>
public static class BetaVideoPreview
{
    /// <summary>The device's preview is a small JPEG; anything larger is not one.</summary>
    public const int MaxBytes = 512 * 1024;

    /// <summary>
    /// The picture without anything but its pixels, or null when there is none, or it is too large, damaged or of a kind
    /// that cannot be cleaned: a clip can do without a preview, and is never refused for one.
    /// </summary>
    /// <param name="picture">The picture as sent.</param>
    /// <returns>The picture to store.</returns>
    public static byte[]? Clean(byte[]? picture)
    {
        if (picture is not { Length: > 0 and <= MaxBytes } || !ImageMetadataStripper.CanStrip(picture))
        {
            return null;
        }

        try
        {
            return StoredPhotoSanitizer.SanitizeForPublic(picture);
        }
        catch (UserFacingException)
        {
            return null;
        }
    }
}
