// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;
using SkiaSharp;

namespace Blocwerk.Core.EarlierPhotos;

/// <summary>The plain picture that takes a removed photo's place.</summary>
internal static class GreyPhoto
{
    public const string ContentType = "image/jpeg";

    private const byte Shade = 0x9E;

    /// <summary>
    /// A grey JPEG with the pixel size and the orientation of <paramref name="photo"/>: holds are fractions of the picture,
    /// so they stay in place. Bytes that are no picture give a small one.
    /// </summary>
    public static byte[] Like(byte[] photo)
    {
        var (width, height) = SizeOf(photo);
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Gray8, SKAlphaType.Opaque));
        bitmap.GetPixelSpan().Fill(Shade);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 60);
        return StoredPhotoSanitizer.WithOrientationOf(photo, data.ToArray());
    }

    private static (int Width, int Height) SizeOf(byte[] photo)
    {
        using var stream = new SKMemoryStream(photo);
        using var codec = SKCodec.Create(stream);
        return codec is { Info: { Width: > 0, Height: > 0 } info } ? (info.Width, info.Height) : (800, 600);
    }
}
