// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Runtime.InteropServices;
using SkiaSharp;

namespace Blocwerk.Core.Recognition.Pull;

/// <summary>
/// A panel photo at its stored size, decoded once into a single buffer of four bytes a pixel: a photo of 48 megapixels takes
/// 192 MB, and nothing more while it is read. A photo that lies turned in its file is not turned in memory; the pixels are
/// looked up where they lie.
/// </summary>
internal sealed class PullPhoto
{
    private const int Bytes = 4;

    private readonly byte[] pixels;
    private readonly int first;
    private readonly int right;
    private readonly int down;

    /// <summary>Initializes a new instance of the <see cref="PullPhoto"/> class.</summary>
    /// <param name="width">The width in pixels as it lies in the file.</param>
    /// <param name="height">The height in pixels as it lies in the file.</param>
    /// <param name="pixels">Red, green, blue and a fourth byte a pixel, row by row.</param>
    /// <param name="origin">How it is turned to stand upright.</param>
    public PullPhoto(int width, int height, byte[] pixels, SKEncodedOrigin origin)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, Bytes * width * height);
        this.pixels = pixels;
        (Width, Height) = origin >= SKEncodedOrigin.LeftTop ? (height, width) : (width, height);
        var last = (width * height) - 1;

        // The pixel that is top left when upright, and the way from there to the next one right and down.
        (first, right, down) = origin switch
        {
            SKEncodedOrigin.TopRight => (width - 1, -1, width),
            SKEncodedOrigin.BottomRight => (last, -1, -width),
            SKEncodedOrigin.BottomLeft => (last - width + 1, 1, -width),
            SKEncodedOrigin.LeftTop => (0, width, 1),
            SKEncodedOrigin.RightTop => (last - width + 1, -width, 1),
            SKEncodedOrigin.RightBottom => (last, -width, -1),
            SKEncodedOrigin.LeftBottom => (width - 1, width, -1),
            _ => (0, 1, width),
        };
    }

    /// <summary>Gets the width in pixels, upright.</summary>
    public int Width { get; }

    /// <summary>Gets the height in pixels, upright.</summary>
    public int Height { get; }

    /// <summary>Decodes a photo, or answers null when Skia cannot read it.</summary>
    public static PullPhoto? TryOpen(byte[] photo)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(photo));
        if (codec is null)
        {
            return null;
        }

        var stored = codec.Info;
        var info = new SKImageInfo(
            stored.Width, stored.Height, SKColorType.Rgba8888, stored.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul, stored.ColorSpace);
        var pixels = new byte[info.BytesSize];
        var pinned = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            return codec.GetPixels(info, pinned.AddrOfPinnedObject()) is SKCodecResult.Success or SKCodecResult.IncompleteInput
                ? new PullPhoto(info.Width, info.Height, pixels, codec.EncodedOrigin)
                : null;
        }
        finally
        {
            pinned.Free();
        }
    }

    /// <summary>One colour (0 red, 1 green, 2 blue) of a pixel; beyond the edge, that of the nearest pixel.</summary>
    public byte At(int x, int y, int color) =>
        pixels[(Bytes * (first + (Math.Clamp(x, 0, Width - 1) * right) + (Math.Clamp(y, 0, Height - 1) * down))) + color];
}
