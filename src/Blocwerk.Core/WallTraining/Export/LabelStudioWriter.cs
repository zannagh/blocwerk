// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.Json.Nodes;

namespace Blocwerk.Core.WallTraining.Export;

/// <summary>
/// The download's label-studio folder: one task per photo with our labels as an annotation and the detector's as a
/// prediction, the label setup they belong to, and how to open it. Pictures are the files in images/, not copies.
/// </summary>
public sealed class LabelStudioWriter
{
    private const string Folder = "label-studio/";
    private const string LabelsName = "labels";
    private const string ImageName = "image";

    private static readonly string[] Colours = ["#e8590c", "#1971c2"];

    private readonly JsonArray tasks = [];

    /// <summary>Adds a photo, its file named relative to the download's root.</summary>
    public void Add(string fileName, Guid bundleId, string split, ExportFrame frame, string? model)
    {
        var task = new JsonObject
        {
            ["data"] = new JsonObject
            {
                [ImageName] = $"/data/local-files/?d={fileName}",
                ["bundle"] = bundleId.ToString(),
                ["split"] = split,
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

        tasks.Add(task);
    }

    /// <summary>The folder's files, named relative to the download's root.</summary>
    public IEnumerable<(string Name, string Text)> Files() =>
    [
        ($"{Folder}tasks.json", tasks.ToJsonString()),
        ($"{Folder}config.xml", Config()),
        ($"{Folder}README.txt", Readme),
    ];

    private static string Config() =>
        $"<View>\n  <Image name=\"{ImageName}\" value=\"${ImageName}\" zoom=\"true\"/>\n  <PolygonLabels name=\"{LabelsName}\" toName=\"{ImageName}\">\n"
        + string.Concat(ExportLabel.ClassNames.Select((name, i) => $"    <Label value=\"{name}\" background=\"{Colours[i]}\"/>\n"))
        + "  </PolygonLabels>\n</View>\n";

    // Numbered in the frame's order: "label-3" is the third line of the photo's file in labels/.
    private static JsonArray Regions(string prefix, IReadOnlyList<ExportLabel> labels, ExportFrame frame) =>
        new([.. labels.Select((label, i) => (JsonNode)new JsonObject
        {
            ["id"] = $"{prefix}-{i + 1}",
            ["type"] = "polygonlabels",
            ["from_name"] = LabelsName,
            ["to_name"] = ImageName,
            ["original_width"] = frame.Width,
            ["original_height"] = frame.Height,
            ["image_rotation"] = 0,
            ["value"] = new JsonObject
            {
                ["points"] = new JsonArray([.. label.Outline.Select(p => (JsonNode)new JsonArray(Percent(p[0], frame.Width), Percent(p[1], frame.Height)))]),
                ["polygonlabels"] = new JsonArray(ExportLabel.ClassNames[label.Class]),
            },
        })]);

    private static double Percent(double value, int size) => Math.Round(Math.Clamp(100 * value / size, 0, 100), 4);

    private const string Readme = """
        Opening this download in Label Studio

        1. Unpack the whole download into a folder of its own, for example /data/training.
        2. Start Label Studio with these two settings:
             LABEL_STUDIO_LOCAL_FILES_SERVING_ENABLED=true
             LABEL_STUDIO_LOCAL_FILES_DOCUMENT_ROOT=/data/training
        3. Make a project and paste config.xml as its labeling setup (Code view).
        4. Settings > Cloud Storage > Add Source Storage > Local Files, with the path /data/training/images.
           Press Save, not "Save & Sync": the tasks come from tasks.json.
        5. Import tasks.json.

        The annotation holds the labels a person checked, the prediction what the detector had proposed.
        Grey parts of a picture are not checked; do not label anything there.
        A polygon has no holes, so a hold with one is filled ("filledHoles" in a task's data counts them).
        coco/ keeps the holes.
        Export as JSON to keep the ids: "label-3" is the third line of the photo's file in labels/.
        When a later download lists a photo in withdrawn.json, delete its task here too ("bundle" in the task's data).
        """;
}
