// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using SkiaSharp;

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>A small copy of a bundle's image.jpg, in which people are painted grey already.</summary>
public static class TrainingReviewThumbnail
{
    public const int LongSide = 480;

    /// <summary>Null when the picture cannot be decoded.</summary>
    public static byte[]? Of(byte[] jpeg)
    {
        using var source = SKBitmap.Decode(jpeg);
        if (source is null)
        {
            return null;
        }

        var scale = Math.Min(1d, LongSide / (double)Math.Max(source.Width, source.Height));
        var size = new SKImageInfo(Math.Max(1, (int)(source.Width * scale)), Math.Max(1, (int)(source.Height * scale)));
        using var small = source.Resize(size, new SKSamplingOptions(SKCubicResampler.Mitchell));
        using var data = small?.Encode(SKEncodedImageFormat.Jpeg, 80);
        return data?.ToArray();
    }
}
