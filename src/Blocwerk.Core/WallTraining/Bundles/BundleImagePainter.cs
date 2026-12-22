// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;
using SkiaSharp;

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>
/// The bundle's image.jpg: the stored photo (already upright and without metadata), with every area marked as a person
/// painted grey for good, so a face never leaves the server. The original stays in the private project.
/// </summary>
public static class BundleImagePainter
{
    public static readonly SKColor Grey = new(128, 128, 128);
    private const int Quality = 95;

    /// <summary>Paints the areas that show people grey; a photo without any comes back unchanged.</summary>
    /// <returns>The image and how many areas were painted.</returns>
    public static (byte[] Image, int Painted) Paint(byte[] stored, IReadOnlyList<TrainingArea> areas)
    {
        var people = areas.Where(a => a.Kind == TrainingAreaKind.Ignore && a.Reason == TrainingIgnoreReason.Person).ToList();
        if (people.Count == 0)
        {
            return (stored, 0);
        }

        using var bitmap = SKBitmap.Decode(stored) ?? throw new InvalidDataException("The stored photo cannot be read.");
        using (var canvas = new SKCanvas(bitmap))
        using (var paint = new SKPaint { Color = Grey, Style = SKPaintStyle.Fill, IsAntialias = false })
        {
            foreach (var area in people)
            {
                using var path = new SKPath();
                path.AddPoly([.. area.Points.Select(p => new SKPoint((float)(p.X * bitmap.Width), (float)(p.Y * bitmap.Height)))]);
                canvas.DrawPath(path, paint);
            }
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, Quality) ?? throw new InvalidDataException("The bundle image cannot be written.");
        return (ImageMetadataStripper.Strip(data.ToArray()), people.Count);
    }
}
