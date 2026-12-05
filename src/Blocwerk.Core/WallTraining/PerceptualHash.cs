// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using SkiaSharp;

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// A 64-bit DCT hash of a picture's coarse light and dark: near-identical pictures differ in few bits. Used to keep
/// photos of the same thing in one split, never to tell one user about another's photo.
/// </summary>
public static class PerceptualHash
{
    private const int Grid = 32;
    private const int Low = 8;

    /// <summary>Bits two hashes may differ in and still count as similar. A starting guess, to be tuned on real photos.</summary>
    public const int SimilarBits = 10;

    public static (long Hash, long Mirrored) Of(SKBitmap bitmap)
    {
        var grey = Greys(bitmap);
        var mirrored = new double[Grid * Grid];
        for (var i = 0; i < grey.Length; i++)
        {
            mirrored[i] = grey[(i / Grid * Grid) + (Grid - 1 - (i % Grid))];
        }

        return (Hash(grey), Hash(mirrored));
    }

    public static int Distance(long a, long b) => System.Numerics.BitOperations.PopCount((ulong)(a ^ b));

    /// <summary>Whether the second picture, or its mirror image, is close to the first.</summary>
    public static bool Similar(long hash, long otherHash, long otherMirrored) =>
        Distance(hash, otherHash) <= SimilarBits || Distance(hash, otherMirrored) <= SimilarBits;

    private static double[] Greys(SKBitmap bitmap)
    {
        using var source = SKImage.FromBitmap(bitmap);
        using var small = new SKBitmap(new SKImageInfo(Grid, Grid, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var pixmap = small.PeekPixels();
        source.ScalePixels(pixmap, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        var grey = new double[Grid * Grid];
        for (var i = 0; i < grey.Length; i++)
        {
            var c = small.GetPixel(i % Grid, i / Grid);
            grey[i] = (0.299 * c.Red) + (0.587 * c.Green) + (0.114 * c.Blue);
        }

        return grey;
    }

    private static long Hash(double[] grey)
    {
        var low = new double[Low * Low];
        for (var i = 0; i < low.Length; i++)
        {
            low[i] = Coefficient(grey, i % Low, i / Low);
        }

        var median = low.Skip(1).Order().ElementAt((low.Length - 1) / 2);
        var hash = 0L;
        for (var i = 1; i < low.Length; i++)
        {
            if (low[i] > median)
            {
                hash |= 1L << i;
            }
        }

        return hash;
    }

    private static double Coefficient(double[] grey, int u, int v)
    {
        var sum = 0d;
        for (var y = 0; y < Grid; y++)
        {
            var cy = Math.Cos((2 * y + 1) * v * Math.PI / (2 * Grid));
            for (var x = 0; x < Grid; x++)
            {
                sum += grey[(y * Grid) + x] * Math.Cos((2 * x + 1) * u * Math.PI / (2 * Grid)) * cy;
            }
        }

        return sum;
    }
}
