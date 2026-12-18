// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using SkiaSharp;

namespace Blocwerk.Core.Public;

/// <summary>
/// The picture a visitor gets of someone who does not share their info: made on the server from the original, shrunk to
/// a handful of pixels, blurred and encoded anew, so no face, no detail and no metadata of the original is in it. The
/// original never leaves the server for that person.
/// </summary>
public static class BlurredAvatar
{
    /// <summary>The side of the served image, in pixels.</summary>
    public const int Size = 48;

    // What is left of the original before the blur: 6 by 6 pixels.
    private const int Kept = 6;

    /// <summary>The blurred image as a JPEG, or null when the original cannot be decoded.</summary>
    /// <param name="original">The stored avatar.</param>
    /// <returns>A small JPEG with no metadata, or null.</returns>
    public static byte[]? Make(byte[] original)
    {
        using var stream = new SKMemoryStream(original);
        using var codec = SKCodec.Create(stream);
        using var source = codec is null ? null : SKBitmap.Decode(codec);
        if (source is null)
        {
            return null;
        }

        var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);
        using var tiny = source.Resize(new SKImageInfo(Kept, Kept, SKColorType.Rgba8888, SKAlphaType.Opaque), sampling);
        if (tiny is null)
        {
            return null;
        }

        using var surface = SKSurface.Create(new SKImageInfo(Size, Size, SKColorType.Rgba8888, SKAlphaType.Opaque));
        using var paint = new SKPaint { ImageFilter = SKImageFilter.CreateBlur(Size / 6f, Size / 6f) };
        using var image = SKImage.FromBitmap(tiny);
        surface.Canvas.Clear(SKColors.Gray);
        surface.Canvas.DrawImage(image, new SKRect(-Size / 4f, -Size / 4f, Size * 1.25f, Size * 1.25f), sampling, paint);
        using var snapshot = surface.Snapshot();
        using var encoded = snapshot.Encode(SKEncodedImageFormat.Jpeg, 70);
        return encoded.ToArray();
    }
}
