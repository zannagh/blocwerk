// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using SkiaSharp;

namespace Blocwerk.Core.Public;

/// <summary>
/// The picture a visitor gets of someone who does not share their info: made on the server from the original, cropped,
/// shrunk to 6 by 6 pixels, blurred, tinted, given a little noise and encoded anew. The crop, the tint and the noise come
/// from the visit (<see cref="HiddenAvatar"/>), so the bytes and the exact colours differ on every visit and every wall
/// and the same image is never served twice to be compared. No face, no detail and no metadata of the original is in it.
/// It still carries the picture's rough colours: someone who compares colour signatures of many visits with a picture
/// they already know can tell it apart from others; it does not protect against that.
/// </summary>
public static class BlurredAvatar
{
    /// <summary>The side of the served image, in pixels.</summary>
    public const int Size = 48;

    /// <summary>The bytes of variation <see cref="Make"/> needs.</summary>
    public const int VariationBytes = 16;

    // What is left of the original before the blur: 6 by 6 pixels.
    private const int Kept = 6;

    /// <summary>The blurred image as a JPEG, or null when the original cannot be decoded.</summary>
    /// <param name="original">The stored avatar.</param>
    /// <param name="variation">At least <see cref="VariationBytes"/> bytes that differ per visit; the same bytes give the same image.</param>
    /// <returns>A small JPEG with no metadata, or null.</returns>
    public static byte[]? Make(byte[] original, ReadOnlySpan<byte> variation)
    {
        if (variation.Length < VariationBytes)
        {
            throw new ArgumentException($"{VariationBytes} bytes of variation are needed.", nameof(variation));
        }

        using var stream = new SKMemoryStream(original);
        using var codec = SKCodec.Create(stream);
        using var source = codec is null ? null : SKBitmap.Decode(codec);
        if (source is null)
        {
            return null;
        }

        var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);
        using var tiny = Shrink(source, variation, sampling);
        using var canvasBitmap = new SKBitmap(new SKImageInfo(Size, Size, SKColorType.Rgba8888, SKAlphaType.Opaque));
        using (var canvas = new SKCanvas(canvasBitmap))
        using (var paint = new SKPaint { ImageFilter = SKImageFilter.CreateBlur(Size / 6f, Size / 6f), ColorFilter = Tint(variation) })
        using (var image = SKImage.FromBitmap(tiny))
        {
            canvas.Clear(SKColors.Gray);
            canvas.DrawImage(image, new SKRect(-Size / 4f, -Size / 4f, Size * 1.25f, Size * 1.25f), sampling, paint);
        }

        AddNoise(canvasBitmap, variation);
        using var result = SKImage.FromBitmap(canvasBitmap);
        using var encoded = result.Encode(SKEncodedImageFormat.Jpeg, 70);
        return encoded.ToArray();
    }

    // A square crop of 78 to 98 percent of the picture, placed by the variation, reduced to 6 by 6.
    private static SKBitmap Shrink(SKBitmap source, ReadOnlySpan<byte> variation, SKSamplingOptions sampling)
    {
        var shorter = Math.Min(source.Width, source.Height);
        var side = Math.Max(1, (int)(shorter * (0.78 + (0.2 * variation[0] / 255))));
        var left = (int)((source.Width - side) * (variation[1] / 255.0));
        var top = (int)((source.Height - side) * (variation[2] / 255.0));
        using var crop = new SKBitmap();
        var cropped = source.ExtractSubset(crop, new SKRectI(left, top, left + side, top + side)) ? crop : source;
        return cropped.Resize(new SKImageInfo(Kept, Kept, SKColorType.Rgba8888, SKAlphaType.Opaque), sampling)
            ?? new SKBitmap(new SKImageInfo(Kept, Kept, SKColorType.Rgba8888, SKAlphaType.Opaque));
    }

    // Each colour channel scaled by 0.88 to 1.12 and moved by up to 10 levels: a hue and brightness shift per visit.
    private static SKColorFilter Tint(ReadOnlySpan<byte> variation)
    {
        float Scale(byte b) => 0.88f + (0.24f * b / 255);
        float Shift(byte b) => ((b / 255f) - 0.5f) * 20 / 255;
        return SKColorFilter.CreateColorMatrix(
        [
            Scale(variation[3]), 0, 0, 0, Shift(variation[6]),
            0, Scale(variation[4]), 0, 0, Shift(variation[7]),
            0, 0, Scale(variation[5]), 0, Shift(variation[8]),
            0, 0, 0, 1, 0,
        ]);
    }

    // Low noise from a generator seeded by the variation, so one visit gets the same image again and another does not.
    private static void AddNoise(SKBitmap bitmap, ReadOnlySpan<byte> variation)
    {
        var random = new Random(BitConverter.ToInt32(variation.Slice(9, 4)));
        var pixels = bitmap.Pixels;
        for (var i = 0; i < pixels.Length; i++)
        {
            byte Jitter(byte value) => (byte)Math.Clamp(value + random.Next(-4, 5), 0, 255);
            pixels[i] = new SKColor(Jitter(pixels[i].Red), Jitter(pixels[i].Green), Jitter(pixels[i].Blue));
        }

        bitmap.Pixels = pixels;
    }
}
