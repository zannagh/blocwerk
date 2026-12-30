// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;
using Blocwerk.Core.Detection.Outlines;
using Blocwerk.Core.WallTraining.Bundles;
using SkiaSharp;

namespace Blocwerk.Core.WallTraining.Export;

/// <summary>
/// Turns a bundle into what COCO and YOLO get. Pixels nobody checked, and ignored ones, are painted grey: otherwise a
/// model would learn "no hold here" where nobody looked. What is kept: the whole photo when it was checked as a whole,
/// else the checked areas and the holds the person edited or said to be right. Only checked holds and the volumes are labels; one cut by the
/// painted edge is dropped when less than half of it is left. A photo whose owner agreed to the hold detector alone gives
/// boxes instead of outlines, the detector's own included, and no arrows.
/// </summary>
public static class ExportFramer
{
    private const int Samples = 8;

    public static ExportFrame Frame(BundleDocument bundle, byte[] image, TrainingLabels? proposal = null)
    {
        var (width, height) = (bundle.Image.Width, bundle.Image.Height);
        var ignored = bundle.Areas.Where(a => a.Kind == nameof(TrainingAreaKind.Ignore)).Select(a => a.Outline).ToList();
        var kept = bundle.WholeImageChecked
            ? [[[0, 0], [width, 0], [width, height], [0, height]]]
            : bundle.Areas.Where(a => a.Kind == nameof(TrainingAreaKind.Checked) && !a.NeedsCheck).Select(a => a.Outline)
                .Concat(bundle.Holds.Where(h => h.CheckedBy == BundleCheckedRule.Edited).Select(h => h.Outline))
                .ToList();

        var purposes = TrainingPurposes.Of(bundle.Rights?.StatementVersion);
        var boxes = !purposes.Contains(TrainingPurposes.Outlines);
        var labels = new List<ExportLabel>();
        var dropped = 0;
        var candidates = bundle.Holds.Where(h => h.Checked).Select(h => new ExportLabel(ExportLabel.Hold, h.Outline, h.Holes) { Pull = h.Pull, Squeeze = h.Squeeze })
            .Concat(bundle.Areas.Where(a => a.Kind == nameof(TrainingAreaKind.Volume)).Select(a => new ExportLabel(ExportLabel.Volume, a.Outline, null)));
        foreach (var label in candidates)
        {
            if (KeptShare(label.Outline, kept, ignored) >= 0.5)
            {
                labels.Add(boxes ? label.Boxed() : label);
            }
            else
            {
                dropped++;
            }
        }

        return new ExportFrame(Paint(image, width, height, kept, ignored, bundle.WholeImageChecked), width, height, labels, dropped, bundle.Holds.Count(h => !h.Checked))
        {
            TrainFor = purposes,
            Proposed = [.. Proposed(proposal, new BundleGeometry(width, height)).Where(l => KeptShare(l.Outline, kept, ignored) >= 0.5).Select(l => boxes ? l.Boxed() : l)],
        };
    }

    private static IEnumerable<ExportLabel> Proposed(TrainingLabels? proposal, BundleGeometry geometry) =>
        (proposal?.Holds ?? []).Select(h => new ExportLabel(h.VolumeHint ? ExportLabel.Volume : ExportLabel.Hold, geometry.Outline(h), geometry.Holes(h)));

    // The share of a label's box that is kept and not ignored, on a grid of sample points.
    private static double KeptShare(double[][] outline, List<double[][]> kept, List<double[][]> ignored)
    {
        var box = BundleGeometry.Box(outline);
        var inside = 0;
        for (var i = 0; i < Samples; i++)
        {
            for (var j = 0; j < Samples; j++)
            {
                var p = new P2(box[0] + ((i + 0.5) * box[2] / Samples), box[1] + ((j + 0.5) * box[3] / Samples));
                if (kept.Any(r => In(r, p)) && !ignored.Any(r => In(r, p)))
                {
                    inside++;
                }
            }
        }

        return inside / (double)(Samples * Samples);
    }

    private static bool In(double[][] ring, P2 point) => ShapeGeometry.Contains([.. ring.Select(p => new P2(p[0], p[1]))], point);

    private static byte[] Paint(byte[] image, int width, int height, List<double[][]> kept, List<double[][]> ignored, bool whole)
    {
        if (whole && ignored.Count == 0)
        {
            return image;
        }

        // SKBitmap.Decode throws, not returns null, for bytes that are no image: ask for a codec first.
        using var data = SKData.CreateCopy(image);
        using var codec = SKCodec.Create(data) ?? throw new InvalidDataException("The bundle image cannot be read.");
        using var bitmap = SKBitmap.Decode(codec) ?? throw new InvalidDataException("The bundle image cannot be read.");
        using (var canvas = new SKCanvas(bitmap))
        using (var grey = new SKPaint { Color = BundleImagePainter.Grey, Style = SKPaintStyle.Fill })
        {
            if (!whole)
            {
                using var keep = Path(kept);
                canvas.Save();
                canvas.ClipPath(keep, SKClipOperation.Difference);
                canvas.DrawRect(0, 0, width, height, grey);
                canvas.Restore();
            }

            using var ignore = Path(ignored);
            canvas.DrawPath(ignore, grey);
        }

        using var encoded = SKImage.FromBitmap(bitmap).Encode(SKEncodedImageFormat.Jpeg, 95);
        return ImageMetadataStripper.Strip(encoded.ToArray());
    }

    private static SKPath Path(IEnumerable<double[][]> rings)
    {
        var path = new SKPath { FillType = SKPathFillType.Winding };
        foreach (var ring in rings)
        {
            path.AddPoly([.. ring.Select(p => new SKPoint((float)p[0], (float)p[1]))]);
        }

        return path;
    }
}
