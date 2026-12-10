// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using SkiaSharp;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>
/// What a stored product picture must be: already scaled by the upload (at most <see cref="MaxEdge"/> pixels on its long
/// edge), at most <see cref="MaxBytes"/>, WebP or JPEG, and an image its header says it is. Anything else is refused.
/// </summary>
public static class HoldProductImage
{
    /// <summary>The longest edge an upload is scaled to.</summary>
    public const int MaxEdge = 512;

    /// <summary>The most bytes a stored picture may have: a 512-pixel WebP is far below it.</summary>
    public const int MaxBytes = 300 * 1024;

    private static readonly Dictionary<SKEncodedImageFormat, string> Types = new()
    {
        [SKEncodedImageFormat.Webp] = "image/webp",
        [SKEncodedImageFormat.Jpeg] = "image/jpeg",
    };

    /// <summary>The content type of <paramref name="image"/>, or a refusal.</summary>
    /// <param name="image">The scaled picture.</param>
    /// <returns>Its content type.</returns>
    /// <exception cref="UserFacingException">It is too big, not an image, or not scaled.</exception>
    public static string Check(byte[] image)
    {
        if (image.Length == 0 || image.Length > MaxBytes)
        {
            throw new UserFacingException($"A product picture can be at most {MaxBytes / 1024} kB.");
        }

        try
        {
            using var codec = SKCodec.Create(new SKMemoryStream(image));
            if (codec is not null && Types.TryGetValue(codec.EncodedFormat, out var type)
                && Math.Max(codec.Info.Width, codec.Info.Height) is > 0 and <= MaxEdge)
            {
                return type;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            // Not an image: refused below.
        }

        throw new UserFacingException("That picture can't be stored: it must be a WebP or JPEG of at most 512 pixels. Upload it again from the product's details.");
    }
}
