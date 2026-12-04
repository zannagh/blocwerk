// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using SkiaSharp;

namespace Blocwerk.Core.ScanCarry;

/// <summary>The colour of a photo at a hold's centre: median a and b of CIE Lab over a small patch (lightness left out).</summary>
internal sealed class ScanColour : IDisposable
{
    private const int Reach = 5;
    private readonly SKBitmap? bitmap;

    public ScanColour(byte[]? photo)
    {
        using var data = photo is null ? null : SKData.CreateCopy(photo);
        using var codec = data is null ? null : SKCodec.Create(data);
        bitmap = codec is null ? null : SKBitmap.Decode(codec);
    }

    /// <summary>The colour at a spot (fractions), or null when the photo does not decode.</summary>
    public (double A, double B)? At(double x, double y)
    {
        if (bitmap is null)
        {
            return null;
        }

        var (cx, cy) = ((int)(x * bitmap.Width), (int)(y * bitmap.Height));
        var labs = new List<(double A, double B)>();
        for (var py = Math.Max(cy - Reach, 0); py <= Math.Min(cy + Reach, bitmap.Height - 1); py++)
        {
            for (var px = Math.Max(cx - Reach, 0); px <= Math.Min(cx + Reach, bitmap.Width - 1); px++)
            {
                labs.Add(ToLab(bitmap.GetPixel(px, py)));
            }
        }

        return labs.Count == 0 ? null : (Median(labs.Select(l => l.A)), Median(labs.Select(l => l.B)));
    }

    public void Dispose() => bitmap?.Dispose();

    /// <summary>The middle value.</summary>
    public static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToList();
        return sorted[sorted.Count / 2];
    }

    private static (double A, double B) ToLab(SKColor c)
    {
        var (r, g, b) = (Linear(c.Red), Linear(c.Green), Linear(c.Blue));
        var x = F(((0.4124 * r) + (0.3576 * g) + (0.1805 * b)) / 0.9505);
        var y = F((0.2126 * r) + (0.7152 * g) + (0.0722 * b));
        var z = F(((0.0193 * r) + (0.1192 * g) + (0.9505 * b)) / 1.089);
        return (500 * (x - y), 200 * (y - z));
    }

    private static double Linear(byte v)
    {
        var s = v / 255.0;
        return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
    }

    private static double F(double t) => t > 0.008856 ? Math.Cbrt(t) : (7.787 * t) + (16.0 / 116);
}
