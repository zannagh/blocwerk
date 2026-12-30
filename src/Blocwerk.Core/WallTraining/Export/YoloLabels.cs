// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Text;

namespace Blocwerk.Core.WallTraining.Export;

/// <summary>
/// A YOLO segmentation label file: one line per label, the class then the outline as fractions of the image. Holes are
/// filled (the format has none). A label that is only a box is its four corners.
/// </summary>
public static class YoloLabels
{
    public static string Write(ExportFrame frame)
    {
        var text = new StringBuilder();
        foreach (var label in frame.Labels)
        {
            text.Append(label.Class.ToString(CultureInfo.InvariantCulture));
            foreach (var point in label.Outline)
            {
                text.Append(' ').Append(Fraction(point[0], frame.Width)).Append(' ').Append(Fraction(point[1], frame.Height));
            }

            text.Append('\n');
        }

        return text.ToString();
    }

    /// <summary>data.yaml for the download's layout: images/{split} with labels/{split} beside it.</summary>
    public static string DataYaml() =>
        "train: images/train\nval: images/val\ntest: images/test\nnames:\n"
        + string.Concat(ExportLabel.ClassNames.Select((name, i) => $"  {i}: {name}\n"));

    private static string Fraction(double value, int size) =>
        Math.Clamp(value / size, 0, 1).ToString("0.######", CultureInfo.InvariantCulture);
}
