// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using SkiaSharp;

namespace Blocwerk.Core.WallTraining.Export;

/// <summary>
/// COCO's uncompressed run-length mask of a shape with holes, which COCO's polygon lists cannot express: runs over the
/// whole image in column order, starting with background. Only the shape's box is drawn.
/// </summary>
public static class CocoRle
{
    public static List<long> Encode(double[][] outline, double[][][] holes, int width, int height)
    {
        var box = Bundles.BundleGeometry.Box(outline);
        var (left, top) = ((int)Math.Max(0, Math.Floor(box[0])), (int)Math.Max(0, Math.Floor(box[1])));
        var right = (int)Math.Min(width, Math.Ceiling(box[0] + box[2]));
        var bottom = (int)Math.Min(height, Math.Ceiling(box[1] + box[3]));
        var mask = Mask(outline, holes, left, top, Math.Max(1, right - left), Math.Max(1, bottom - top));

        var counts = new List<long>();
        var current = false;
        long run = 0;
        void Add(bool on, long length)
        {
            if (on != current)
            {
                counts.Add(run);
                (current, run) = (on, 0);
            }

            run += length;
        }

        for (var x = 0; x < width; x++)
        {
            if (x < left || x >= right)
            {
                Add(false, height);
                continue;
            }

            Add(false, top);
            for (var y = top; y < bottom; y++)
            {
                Add(mask[x - left, y - top], 1);
            }

            Add(false, height - bottom);
        }

        counts.Add(run);
        return counts;
    }

    private static bool[,] Mask(double[][] outline, double[][][] holes, int left, int top, int w, int h)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(w, h, SKColorType.Alpha8, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap))
        using (var path = new SKPath { FillType = SKPathFillType.EvenOdd })
        using (var paint = new SKPaint { Color = SKColors.Black, IsAntialias = false, Style = SKPaintStyle.Fill })
        {
            canvas.Clear(SKColors.Transparent);
            foreach (var ring in holes.Prepend(outline))
            {
                path.AddPoly([.. ring.Select(p => new SKPoint((float)(p[0] - left), (float)(p[1] - top)))]);
            }

            canvas.DrawPath(path, paint);
        }

        var mask = new bool[w, h];
        for (var x = 0; x < w; x++)
        {
            for (var y = 0; y < h; y++)
            {
                mask[x, y] = bitmap.GetPixel(x, y).Alpha > 127;
            }
        }

        return mask;
    }
}
