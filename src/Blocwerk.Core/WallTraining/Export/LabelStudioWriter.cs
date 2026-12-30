// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Blocwerk.Core.WallTraining.Export;

/// <summary>
/// The download's label-studio folder: one task per photo with our labels as an annotation and the detector's as a
/// prediction, the label setup they belong to, and how to open it. Pictures are the files in images/, not copies.
/// The tasks go into files of a size Label Studio takes, and no more than one such file is kept in memory.
/// </summary>
public sealed class LabelStudioWriter(int partBytes = LabelStudioWriter.PartBytes)
{
    /// <summary>The size a task file is closed at. Label Studio's guide names 50 MB as the most for one import.</summary>
    public const int PartBytes = 25_000_000;

    private const string Folder = "label-studio/";
    private const string LabelsName = "labels";
    private const string BoxesName = "boxes";
    private const string ImageName = "image";

    private const string Readme = """
        Opening this download in Label Studio

        1. Unpack the whole download into a folder of its own, for example /data/training.
        2. Start Label Studio with these two settings:
             LABEL_STUDIO_LOCAL_FILES_SERVING_ENABLED=true
             LABEL_STUDIO_LOCAL_FILES_DOCUMENT_ROOT=/data/training
        3. Make a project and paste config.xml as its labeling setup (Code view).
        4. Settings > Cloud Storage > Add Source Storage > Local Files, with the path /data/training/images.
           Press Save, not "Save & Sync": the tasks come from the next step.
        5. Import tasks-01.json, and every further tasks file there is.

        The annotation holds the labels a person checked, the prediction what the detector had proposed.
        Grey parts of a picture are not checked; do not label anything there.
        A polygon has no holes, so a hold with one is filled ("filledHoles" in a task's data counts them).
        coco/ keeps the holes.
        A photo its owner gave for finding holds alone has rectangles instead of polygons; README.txt beside images/ says how many.
        Export as JSON to keep the ids: "label-3" is the third line of the photo's file in labels/.
        When a later download lists a photo in withdrawn.json, delete its task here too ("bundle" in the task's data).
        """;

    private static readonly string[] Colours = ["#e8590c", "#1971c2"];

    private MemoryStream part = new();
    private int parts;

    /// <summary>Adds a photo, its file named relative to the download's root.</summary>
    /// <returns>The task file that was full before this photo, to be written now; else null.</returns>
    public (string Name, byte[] Content)? Add(string fileName, Guid bundleId, string split, ExportFrame frame, string? model)
    {
        var task = new JsonObject
        {
            ["data"] = new JsonObject
            {
                [ImageName] = $"/data/local-files/?d={fileName}",
                ["bundle"] = bundleId.ToString(),
                ["split"] = split,
                ["trainFor"] = new JsonArray([.. frame.TrainFor.Select(p => (JsonNode?)p)]),
                ["filledHoles"] = frame.Labels.Count(l => l.Holes is { Length: > 0 }),
            },
            ["annotations"] = new JsonArray(new JsonObject { ["result"] = Regions("label", frame.Labels, frame) }),
        };
        if (frame.Proposed.Count > 0)
        {
            task["predictions"] = new JsonArray(new JsonObject
            {
                ["model_version"] = string.IsNullOrEmpty(model) ? "detector" : model,
                ["result"] = Regions("proposed", frame.Proposed, frame),
            });
        }

        var text = Encoding.UTF8.GetBytes(task.ToJsonString());
        (string Name, byte[] Content)? full = part.Length > 0 && part.Length + text.Length > partBytes ? Close() : null;
        part.Write(part.Length == 0 ? "["u8 : ",\n"u8);
        part.Write(text);
        return full;
    }

    /// <summary>The last task file and the folder's other files, named relative to the download's root.</summary>
    public IEnumerable<(string Name, byte[] Content)> Finish() =>
    [
        Close(),
        ($"{Folder}config.xml", Encoding.UTF8.GetBytes(Config())),
        ($"{Folder}README.txt", Encoding.UTF8.GetBytes(Readme)),
    ];

    private (string Name, byte[] Content) Close()
    {
        part.Write(part.Length == 0 ? "[]"u8 : "]"u8);
        var content = part.ToArray();
        part = new MemoryStream();
        return ($"{Folder}tasks-{++parts:D2}.json", content);
    }

    private static string Config() =>
        $"<View>\n  <Image name=\"{ImageName}\" value=\"${ImageName}\" zoom=\"true\"/>\n  <PolygonLabels name=\"{LabelsName}\" toName=\"{ImageName}\">\n"
        + string.Concat(ExportLabel.ClassNames.Select((name, i) => $"    <Label value=\"{name}\" background=\"{Colours[i]}\"/>\n"))
        + $"  </PolygonLabels>\n  <RectangleLabels name=\"{BoxesName}\" toName=\"{ImageName}\">\n"
        + string.Concat(ExportLabel.ClassNames.Select((name, i) => $"    <Label value=\"{name}\" background=\"{Colours[i]}\"/>\n"))
        + "  </RectangleLabels>\n</View>\n";

    // Numbered in the frame's order: "label-3" is the third line of the photo's file in labels/.
    private static JsonArray Regions(string prefix, IReadOnlyList<ExportLabel> labels, ExportFrame frame) =>
        new([.. labels.Select((label, i) => (JsonNode)new JsonObject
        {
            ["id"] = $"{prefix}-{i + 1}",
            ["type"] = label.IsBox ? "rectanglelabels" : "polygonlabels",
            ["from_name"] = label.IsBox ? BoxesName : LabelsName,
            ["to_name"] = ImageName,
            ["original_width"] = frame.Width,
            ["original_height"] = frame.Height,
            ["image_rotation"] = 0,
            ["value"] = label.IsBox ? Rectangle(label, frame) : Polygon(label, frame),
        })]);

    private static JsonObject Polygon(ExportLabel label, ExportFrame frame) => new()
    {
        ["points"] = new JsonArray([.. label.Outline.Select(p => (JsonNode)new JsonArray(Percent(p[0], frame.Width), Percent(p[1], frame.Height)))]),
        ["polygonlabels"] = new JsonArray(ExportLabel.ClassNames[label.Class]),
    };

    // The first corner is the top left one, the third the bottom right one.
    private static JsonObject Rectangle(ExportLabel label, ExportFrame frame)
    {
        var (left, top) = (Percent(label.Outline[0][0], frame.Width), Percent(label.Outline[0][1], frame.Height));
        var (right, bottom) = (Percent(label.Outline[2][0], frame.Width), Percent(label.Outline[2][1], frame.Height));
        return new JsonObject
        {
            ["x"] = left,
            ["y"] = top,
            ["width"] = Math.Round(right - left, 4),
            ["height"] = Math.Round(bottom - top, 4),
            ["rotation"] = 0,
            ["rectanglelabels"] = new JsonArray(ExportLabel.ClassNames[label.Class]),
        };
    }

    private static double Percent(double value, int size) => Math.Round(Math.Clamp(100 * value / size, 0, 100), 4);
}
