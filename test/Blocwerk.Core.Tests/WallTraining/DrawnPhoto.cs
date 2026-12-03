// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using SkiaSharp;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Drawn stand-ins for photos: a grey wall with coloured blobs placed by a seed. No real photo is ever used.</summary>
internal static class DrawnPhoto
{
    public static byte[] Jpeg(int seed = 1, int width = 1200, int height = 900) => Encode(seed, width, height, SKEncodedImageFormat.Jpeg);

    public static byte[] Encode(int seed, int width, int height, SKEncodedImageFormat format)
    {
        using var bitmap = Draw(seed, width, height);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, 92);
        return data.ToArray();
    }

    private static SKBitmap Draw(int seed, int width, int height)
    {
        var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(new SKColor(120, 110, 100));
        var random = new Random(seed);
        using var paint = new SKPaint { IsAntialias = true };
        for (var i = 0; i < 25; i++)
        {
            paint.Color = new SKColor((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));
            canvas.DrawCircle(random.Next(width), random.Next(height), random.Next(width / 40, width / 8), paint);
        }

        return bitmap;
    }
}
