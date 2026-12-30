// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using SkiaSharp;

namespace Blocwerk.Core.Recognition.Pull;

/// <summary>A panel photo decoded once, upright and at its stored size, as red, green and blue in a row for each pixel.</summary>
internal sealed class PullPhoto
{
    private readonly byte[] pixels;

    /// <summary>Initializes a new instance of the <see cref="PullPhoto"/> class.</summary>
    /// <param name="width">Its width in pixels.</param>
    /// <param name="height">Its height in pixels.</param>
    /// <param name="pixels">Three bytes a pixel, row by row from the top.</param>
    public PullPhoto(int width, int height, byte[] pixels)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, 3L * width * height);
        (Width, Height) = (width, height);
        this.pixels = pixels;
    }

    /// <summary>Gets the width in pixels.</summary>
    public int Width { get; }

    /// <summary>Gets the height in pixels.</summary>
    public int Height { get; }

    /// <summary>Decodes a photo, or answers null when Skia cannot read it.</summary>
    public static PullPhoto? TryOpen(byte[] photo)
    {
        using var decoded = SKBitmap.Decode(photo);
        if (decoded is null)
        {
            return null;
        }

        using var turned = ImageRendition.Reorient(decoded, ImageRendition.OriginOf(photo));
        using var plain = (turned ?? decoded).Copy(SKColorType.Rgba8888);
        if (plain is null)
        {
            return null;
        }

        var pixels = new byte[3 * plain.Width * plain.Height];
        for (var y = 0; y < plain.Height; y++)
        {
            var row = plain.GetPixelSpan().Slice(y * plain.RowBytes, 4 * plain.Width);
            var to = pixels.AsSpan(3 * y * plain.Width, 3 * plain.Width);
            for (var x = 0; x < plain.Width; x++)
            {
                row.Slice(4 * x, 3).CopyTo(to[(3 * x)..]);
            }
        }

        return new PullPhoto(plain.Width, plain.Height, pixels);
    }

    /// <summary>One colour (0 red, 1 green, 2 blue) of a pixel; beyond the edge, that of the nearest pixel.</summary>
    public byte At(int x, int y, int color) =>
        pixels[(3 * ((Math.Clamp(y, 0, Height - 1) * Width) + Math.Clamp(x, 0, Width - 1))) + color];
}
