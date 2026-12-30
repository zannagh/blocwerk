// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using SkiaSharp;

namespace Blocwerk.Browser.Seed;

/// <summary>An invented wall in portrait, drawn, with the outline of every hold on it in pixels.</summary>
internal sealed record SeedDrawnWall(byte[] Jpeg, IReadOnlyList<double[][]> Outlines)
{
    public const int Width = 900;
    public const int Height = 1200;

    private static readonly uint[] Colors = [0xffd8453e, 0xff2f73c9, 0xffe7b731, 0xff3d9a58, 0xffe88a34, 0xff7a4fa8, 0xff2b2b2f];

    public static SeedDrawnWall Draw(int seed)
    {
        var random = new Random(seed);
        using var bitmap = new SKBitmap(Width, Height);
        var outlines = new List<double[][]>();
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(new SKColor(seed % 2 == 0 ? 0xffcda775 : 0xffc9c4ba));
            for (var row = 0; row < 6; row++)
            {
                for (var column = 0; column < 4; column++)
                {
                    var x = 130 + (column * 210) + random.Next(-55, 55);
                    var y = 120 + (row * 175) + random.Next(-45, 45);
                    outlines.Add(Hold(canvas, random, x, y));
                }
            }

            using var mat = new SKPaint { Color = new SKColor(0xff2d3b57) };
            canvas.DrawRect(0, Height - 90, Width, 90, mat);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 85);
        return new SeedDrawnWall(data.ToArray(), outlines);
    }

    private static double[][] Hold(SKCanvas canvas, Random random, int x, int y)
    {
        var size = random.Next(24, 58);
        var ring = Enumerable.Range(0, 11).Select(i =>
        {
            var angle = i * Math.PI * 2 / 11;
            var reach = size * (0.8 + (random.NextDouble() * 0.4));
            return new[] { Math.Round(x + (Math.Cos(angle) * reach * 1.15), 1), Math.Round(y + (Math.Sin(angle) * reach), 1) };
        }).ToArray();
        using var shape = new SKPath();
        shape.AddPoly([.. ring.Select(p => new SKPoint((float)p[0], (float)p[1]))]);
        using var fill = new SKPaint { Color = new SKColor(Colors[random.Next(Colors.Length)]), IsAntialias = true };
        canvas.DrawPath(shape, fill);
        return ring;
    }
}
