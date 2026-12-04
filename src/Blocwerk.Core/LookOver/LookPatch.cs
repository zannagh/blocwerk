// <copyright file="LookPatch.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using SkiaSharp;

namespace Blocwerk.Core.LookOver;

/// <summary>
/// A square piece of a photo, resampled, as three sRGB planes of 0..1, row by row: what <see cref="UnchangedLook"/>
/// compares. Parts outside the photo are black.
/// </summary>
internal sealed class LookPatch
{
    private LookPatch(int size, float[] r, float[] g, float[] b)
    {
        Size = size;
        R = r;
        G = g;
        B = b;
    }

    /// <summary>Gets the side, px.</summary>
    public int Size { get; }

    /// <summary>Gets the red plane.</summary>
    public float[] R { get; }

    /// <summary>Gets the green plane.</summary>
    public float[] G { get; }

    /// <summary>Gets the blue plane.</summary>
    public float[] B { get; }

    /// <summary>
    /// Cuts a <paramref name="size"/> square centred on (<paramref name="cx"/>, <paramref name="cy"/>), taking
    /// <paramref name="step"/> photo pixels per patch pixel (averaged when it shrinks).
    /// </summary>
    public static LookPatch Cut(SKBitmap photo, double cx, double cy, double step, int size)
    {
        var (r, g, b) = (new float[size * size], new float[size * size], new float[size * size]);
        var bgr = photo.ColorType == SKColorType.Bgra8888;
        var pixels = photo.GetPixelSpan();
        var sub = Math.Clamp((int)Math.Ceiling(step), 1, 4);
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var sum = (R: 0f, G: 0f, B: 0f);
                for (var j = 0; j < sub; j++)
                {
                    for (var i = 0; i < sub; i++)
                    {
                        var sx = cx + ((x - (size / 2.0) + ((i + 0.5) / sub) - 0.5) * step);
                        var sy = cy + ((y - (size / 2.0) + ((j + 0.5) / sub) - 0.5) * step);
                        var p = Bilinear(pixels, photo.Width, photo.Height, photo.RowBytes, sx, sy);
                        sum = (sum.R + p.R, sum.G + p.G, sum.B + p.B);
                    }
                }

                var n = sub * sub * 255f;
                var at = (y * size) + x;
                (r[at], g[at], b[at]) = bgr ? (sum.B / n, sum.G / n, sum.R / n) : (sum.R / n, sum.G / n, sum.B / n);
            }
        }

        return new LookPatch(size, r, g, b);
    }

    /// <summary>The <paramref name="size"/> square of this patch whose top left corner is (<paramref name="left"/>, <paramref name="top"/>).</summary>
    public LookPatch Window(int left, int top, int size)
    {
        var (r, g, b) = (new float[size * size], new float[size * size], new float[size * size]);
        for (var y = 0; y < size; y++)
        {
            Array.Copy(R, ((top + y) * Size) + left, r, y * size, size);
            Array.Copy(G, ((top + y) * Size) + left, g, y * size, size);
            Array.Copy(B, ((top + y) * Size) + left, b, y * size, size);
        }

        return new LookPatch(size, r, g, b);
    }

    /// <summary>The same patch, each plane blurred.</summary>
    public LookPatch Blurred(double sigma) => new(Size, Blur(R, Size, sigma), Blur(G, Size, sigma), Blur(B, Size, sigma));

    /// <summary>The CIE lightness of each pixel, 0..100.</summary>
    public float[] Lightness()
    {
        var l = new float[R.Length];
        for (var i = 0; i < l.Length; i++)
        {
            l[i] = (float)LookColour.Lab(LookColour.Linear(R[i]), LookColour.Linear(G[i]), LookColour.Linear(B[i])).L;
        }

        return l;
    }

    /// <summary>A Gaussian blur of one plane (edges mirrored, as OpenCV does by default).</summary>
    public static float[] Blur(float[] plane, int size, double sigma)
    {
        var radius = Math.Max(1, (int)Math.Ceiling(3 * sigma));
        var kernel = Enumerable.Range(-radius, (2 * radius) + 1).Select(d => Math.Exp(-(d * d) / (2 * sigma * sigma))).ToArray();
        var total = kernel.Sum();
        var across = new float[plane.Length];
        var result = new float[plane.Length];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var h = 0.0;
                for (var d = -radius; d <= radius; d++)
                {
                    h += kernel[d + radius] * plane[(y * size) + Mirror(x + d, size)];
                }

                across[(y * size) + x] = (float)(h / total);
            }
        }

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var v = 0.0;
                for (var d = -radius; d <= radius; d++)
                {
                    v += kernel[d + radius] * across[(Mirror(y + d, size) * size) + x];
                }

                result[(y * size) + x] = (float)(v / total);
            }
        }

        return result;
    }

    private static int Mirror(int i, int size) => i < 0 ? Math.Min(-i, size - 1) : i >= size ? Math.Max((2 * size) - i - 2, 0) : i;

    private static (float R, float G, float B) Bilinear(ReadOnlySpan<byte> pixels, int width, int height, int rowBytes, double x, double y)
    {
        var (x0, y0) = ((int)Math.Floor(x), (int)Math.Floor(y));
        var (fx, fy) = ((float)(x - x0), (float)(y - y0));
        var (r, g, b) = (0f, 0f, 0f);
        for (var j = 0; j < 2; j++)
        {
            for (var i = 0; i < 2; i++)
            {
                var (px, py) = (x0 + i, y0 + j);
                if (px < 0 || py < 0 || px >= width || py >= height)
                {
                    continue;
                }

                var weight = (i == 0 ? 1 - fx : fx) * (j == 0 ? 1 - fy : fy);
                var at = (py * rowBytes) + (px * 4);
                (r, g, b) = (r + (weight * pixels[at]), g + (weight * pixels[at + 1]), b + (weight * pixels[at + 2]));
            }
        }

        return (r, g, b);
    }
}
