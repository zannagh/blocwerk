// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>The outlines of a frozen version, read from its bundle.json and never from the draft.</summary>
public static class TrainingReviewOutlines
{
    /// <summary>Reads bundle.json alone, not the photo beside it. Null when the bundle cannot be read.</summary>
    public static TrainingReviewShapes? Read(string zipPath)
    {
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            using var json = zip.GetEntry(BundleZip.BundleEntry)?.Open();
            return json is not null && JsonSerializer.Deserialize<BundleDocument>(json, BundleZip.Json) is { Image: not null } bundle
                ? Of(bundle)
                : null;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static TrainingReviewShapes Of(BundleDocument bundle) => new(
        bundle.Image.Width,
        bundle.Image.Height,
        bundle.WholeImageChecked,
        bundle.Areas.Count(a => a.Kind == nameof(TrainingAreaKind.Checked) && !a.NeedsCheck),
        [.. bundle.Holds.Select(h => new TrainingReviewShape(Path([h.Outline, .. h.Holes ?? []]), h.Checked))],
        [.. bundle.Areas.Where(a => a.Kind == nameof(TrainingAreaKind.Volume)).Select(a => Path([a.Outline]))]);

    private static string Path(IEnumerable<double[][]> rings)
    {
        var path = new StringBuilder();
        foreach (var ring in rings.Where(r => r.Length > 1))
        {
            for (var i = 0; i < ring.Length; i++)
            {
                path.Append(i == 0 ? 'M' : 'L')
                    .Append(ring[i][0].ToString(CultureInfo.InvariantCulture))
                    .Append(' ')
                    .Append(ring[i][1].ToString(CultureInfo.InvariantCulture));
            }

            path.Append('Z');
        }

        return path.ToString();
    }
}
