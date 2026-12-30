// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.Json.Nodes;

namespace Blocwerk.Core.WallTraining.Export;

/// <summary>One COCO annotations file per split: images, annotations (box, polygon or mask) and the two categories.</summary>
public sealed class CocoWriter
{
    private readonly JsonArray images = [];
    private readonly JsonArray annotations = [];
    private int nextImage = 1;
    private int nextAnnotation = 1;

    /// <summary>Adds a photo, its file named relative to the download's root.</summary>
    public void Add(string fileName, ExportFrame frame)
    {
        var imageId = nextImage++;
        images.Add(new JsonObject
        {
            ["id"] = imageId,
            ["file_name"] = fileName,
            ["width"] = frame.Width,
            ["height"] = frame.Height,
            ["train_for"] = new JsonArray([.. frame.TrainFor.Select(p => (JsonNode?)p)]),
        });
        foreach (var label in frame.Labels)
        {
            var box = Bundles.BundleGeometry.Box(label.Outline);
            JsonNode segmentation = label.Holes is { Length: > 0 } holes
                ? new JsonObject
                {
                    ["size"] = new JsonArray(frame.Height, frame.Width),
                    ["counts"] = new JsonArray([.. CocoRle.Encode(label.Outline, holes, frame.Width, frame.Height).Select(c => (JsonNode)c)]),
                }
                : new JsonArray(new JsonArray([.. label.Outline.SelectMany(p => p).Select(v => (JsonNode)v)]));
            // A box has no segmentation: none may be learned from it.
            var annotation = new JsonObject
            {
                ["id"] = nextAnnotation++,
                ["image_id"] = imageId,
                ["category_id"] = label.Class + 1,
                ["bbox"] = new JsonArray(box[0], box[1], box[2], box[3]),
                ["area"] = Math.Round(Math.Max(0, Math.Abs(Area(label.Outline)) - (label.Holes ?? []).Sum(h => Math.Abs(Area(h)))), 1),
                ["iscrowd"] = 0,
            };
            if (!label.IsBox)
            {
                annotation["segmentation"] = segmentation;
            }

            AddArrow(annotation, "pull", label.Pull);
            AddArrow(annotation, "squeeze", label.Squeeze);
            annotations.Add(annotation);
        }
    }

    public string Write() => new JsonObject
    {
        ["images"] = images,
        ["annotations"] = annotations,
        ["categories"] = new JsonArray([.. ExportLabel.ClassNames.Select((name, i) => (JsonNode)new JsonObject { ["id"] = i + 1, ["name"] = name })]),
    }.ToJsonString(new JsonSerializerOptions { WriteIndented = false });

    // Fields of our own, which COCO readers pass over; left out where nobody said a direction.
    private static void AddArrow(JsonObject annotation, string name, double[]? arrow)
    {
        if (arrow is [var x, var y])
        {
            annotation[name] = new JsonArray(x, y);
        }
    }

    private static double Area(double[][] ring) =>
        ring.Select((p, i) => (p[0] * ring[(i + 1) % ring.Length][1]) - (ring[(i + 1) % ring.Length][0] * p[1])).Sum() / 2;
}
