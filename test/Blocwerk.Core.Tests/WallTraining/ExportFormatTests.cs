// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;
using Blocwerk.Core.WallTraining.Export;
using SkiaSharp;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>What COCO, YOLO and Label Studio get from a small hand-made bundle on a 100 x 50 photo.</summary>
public sealed class ExportFormatTests
{
    private static readonly double[][] Square = [[10, 10], [30, 10], [30, 30], [10, 30]];
    private static readonly double[][] Hole = [[15, 15], [25, 15], [25, 25], [15, 25]];

    [Fact]
    public void Yolo_WritesTheClassAndTheOutlineAsFractions()
    {
        var frame = new ExportFrame([], 100, 50, [new ExportLabel(ExportLabel.Hold, Square, [Hole]), new ExportLabel(ExportLabel.Volume, Square, null)], 0, 0);

        Assert.Equal("0 0.1 0.2 0.3 0.2 0.3 0.6 0.1 0.6\n1 0.1 0.2 0.3 0.2 0.3 0.6 0.1 0.6\n", YoloLabels.Write(frame));
        Assert.Contains("  0: hold\n  1: volume\n", YoloLabels.DataYaml());
        Assert.DoesNotContain("path:", YoloLabels.DataYaml());
    }

    [Fact]
    public void Coco_ReadsBackToTheSameShapes_AHoleAsAMask()
    {
        var frame = new ExportFrame([], 100, 50, [new ExportLabel(ExportLabel.Volume, Square, null), new ExportLabel(ExportLabel.Hold, Square, [Hole])], 0, 0);
        var coco = new CocoWriter();
        coco.Add("images/train/a.jpg", frame);

        using var json = JsonDocument.Parse(coco.Write());
        var annotations = json.RootElement.GetProperty("annotations");
        var polygon = annotations[0];
        Assert.Equal(2, polygon.GetProperty("category_id").GetInt32());
        Assert.Equal([10d, 10, 20, 20], polygon.GetProperty("bbox").EnumerateArray().Select(v => v.GetDouble()));
        Assert.Equal(Square.SelectMany(p => p), polygon.GetProperty("segmentation")[0].EnumerateArray().Select(v => v.GetDouble()));
        Assert.Equal(400, polygon.GetProperty("area").GetDouble());
        Assert.Equal(300, annotations[1].GetProperty("area").GetDouble());

        var mask = Decode(annotations[1].GetProperty("segmentation"), 100, 50);
        Assert.True(mask[12, 12]);
        Assert.False(mask[20, 20]);
        Assert.False(mask[40, 40]);
        Assert.InRange(mask.Cast<bool>().Count(on => on), 280, 320);
        Assert.Equal(new[] { "hold", "volume" }, json.RootElement.GetProperty("categories").EnumerateArray().Select(c => c.GetProperty("name").GetString()));
    }

    [Fact]
    public void LabelStudio_GetsPercentPolygons_OurLabelsAndTheDetectorsApart_InTheNamesOfItsSetup()
    {
        var frame = new ExportFrame([], 100, 50, [new ExportLabel(ExportLabel.Hold, Square, [Hole]), new ExportLabel(ExportLabel.Volume, [[-5, 0], [120, 0], [50, 60]], null)], 0, 0)
        {
            Proposed = [new ExportLabel(ExportLabel.Hold, Square, null)],
        };
        var writer = new LabelStudioWriter();
        Assert.Null(writer.Add("images/val/a.jpg", Guid.Empty, "val", frame, "detector.onnx"));
        Assert.Null(writer.Add("images/val/b.jpg", Guid.Empty, "val", frame with { Proposed = [] }, null));
        var files = writer.Finish().ToDictionary(f => f.Name, f => System.Text.Encoding.UTF8.GetString(f.Content));

        using var json = JsonDocument.Parse(files["label-studio/tasks-01.json"]);
        var task = json.RootElement[0];
        var labels = task.GetProperty("annotations")[0].GetProperty("result");
        Assert.Equal("[[10,20],[30,20],[30,60],[10,60]]", labels[0].GetProperty("value").GetProperty("points").GetRawText());
        Assert.Equal("[[0,0],[100,0],[50,100]]", labels[1].GetProperty("value").GetProperty("points").GetRawText());
        Assert.Equal("volume", labels[1].GetProperty("value").GetProperty("polygonlabels")[0].GetString());
        Assert.Equal((100, 50), (labels[0].GetProperty("original_width").GetInt32(), labels[0].GetProperty("original_height").GetInt32()));
        Assert.Equal(1, task.GetProperty("data").GetProperty("filledHoles").GetInt32());
        var prediction = task.GetProperty("predictions")[0];
        Assert.Equal("detector.onnx", prediction.GetProperty("model_version").GetString());
        Assert.Equal(1, prediction.GetProperty("result").GetArrayLength());
        Assert.False(json.RootElement[1].TryGetProperty("predictions", out _));

        var config = System.Xml.Linq.XDocument.Parse(files["label-studio/config.xml"]).Root!;
        Assert.Equal(labels[0].GetProperty("from_name").GetString(), config.Element("PolygonLabels")!.Attribute("name")!.Value);
        Assert.Equal(labels[0].GetProperty("to_name").GetString(), config.Element("Image")!.Attribute("name")!.Value);
        Assert.Equal("$image", config.Element("Image")!.Attribute("value")!.Value);
        Assert.Equal(ExportLabel.ClassNames, config.Element("PolygonLabels")!.Elements("Label").Select(l => l.Attribute("value")!.Value));
    }

    [Fact]
    public void ALabelThatIsOnlyABox_IsARectangle_InTheNamesOfTheSetup()
    {
        var boxed = new ExportLabel(ExportLabel.Volume, [[20, 10], [30, 20], [20, 30], [10, 20]], [Hole]) { Pull = [0, 1] }.Boxed();
        var writer = new LabelStudioWriter();
        writer.Add("images/val/a.jpg", Guid.Empty, "val", new ExportFrame([], 100, 50, [boxed], 0, 0), null);
        var files = writer.Finish().ToDictionary(f => f.Name, f => System.Text.Encoding.UTF8.GetString(f.Content));

        Assert.Null(boxed.Holes);
        Assert.Null(boxed.Pull);
        using var json = JsonDocument.Parse(files["label-studio/tasks-01.json"]);
        var region = json.RootElement[0].GetProperty("annotations")[0].GetProperty("result")[0];
        Assert.Equal("{\"x\":10,\"y\":20,\"width\":20,\"height\":40,\"rotation\":0,\"rectanglelabels\":[\"volume\"]}", region.GetProperty("value").GetRawText());
        var setup = System.Xml.Linq.XDocument.Parse(files["label-studio/config.xml"]).Root!.Element("RectangleLabels")!;
        Assert.Equal(region.GetProperty("from_name").GetString(), setup.Attribute("name")!.Value);
        Assert.Equal(ExportLabel.ClassNames, setup.Elements("Label").Select(l => l.Attribute("value")!.Value));
    }

    [Theory]
    [InlineData(1, new[] { 1, 1, 1 })] // Every photo is larger than a file may be: one each.
    [InlineData(900, new[] { 2, 1 })]
    [InlineData(LabelStudioWriter.PartBytes, new[] { 3 })]
    public void LabelStudio_SplitsItsTasks_IntoFilesThatAreWholeOnTheirOwn(int partBytes, int[] photos)
    {
        var frame = new ExportFrame([], 100, 50, [new ExportLabel(ExportLabel.Hold, Square, null)], 0, 0);
        var writer = new LabelStudioWriter(partBytes);
        var files = new List<(string Name, byte[] Content)>();
        foreach (var name in new[] { "a", "b", "c" })
        {
            if (writer.Add($"images/val/{name}.jpg", Guid.Empty, "val", frame, null) is { } full)
            {
                files.Add(full);
            }
        }

        files.AddRange(writer.Finish().Where(f => f.Name.Contains("tasks-")));

        Assert.Equal(photos, files.Select(f => JsonDocument.Parse(f.Content).RootElement.GetArrayLength()));
        Assert.Equal(photos.Select((_, i) => $"label-studio/tasks-{i + 1:D2}.json"), files.Select(f => f.Name));
    }

    [Fact]
    public void LabelStudio_WithoutPhotos_HasAnEmptyTaskFile() =>
        Assert.Equal("[]"u8.ToArray(), new LabelStudioWriter().Finish().First().Content);

    [Fact]
    public void WhatTheDetectorProposed_StaysOnlyWhereThePictureIsNotGrey()
    {
        using var red = new SKBitmap(100, 50);
        using var encoded = SKImage.FromBitmap(red).Encode(SKEncodedImageFormat.Jpeg, 95);
        var bundle = new BundleDocument
        {
            Image = new BundleImage(100, 50, "x", "0", "0", 100, 0),
            Areas = [new BundleArea(Guid.NewGuid(), "Checked", null, [[0, 0], [50, 0], [50, 50], [0, 50]], false, null)],
        };
        var proposal = new TrainingLabels
        {
            Holds = [new TrainingHold { X = 0.2, Y = 0.5, Radius = 0.05, VolumeHint = true }, new TrainingHold { X = 0.8, Y = 0.5, Radius = 0.05 }],
        };

        Assert.Equal(ExportLabel.Volume, Assert.Single(ExportFramer.Frame(bundle, encoded.ToArray(), proposal).Proposed).Class);
    }

    [Fact]
    public void UncheckedPixels_AreGrey_AndALabelMostlyThere_IsDropped()
    {
        using var red = new SKBitmap(100, 50);
        red.Erase(SKColors.Red);
        using var encoded = SKImage.FromBitmap(red).Encode(SKEncodedImageFormat.Jpeg, 95);
        var bundle = new BundleDocument
        {
            Image = new BundleImage(100, 50, "x", "0", "0", 100, 0),
            Rights = new BundleRights("OwnPhoto", null, null, null, 1, "s", null),
            Areas = [new BundleArea(Guid.NewGuid(), "Checked", null, [[0, 0], [50, 0], [50, 50], [0, 50]], false, null)],
            Holds =
            [
                Hold([[10, 10], [20, 10], [20, 20], [10, 20]], true),
                Hold([[45, 10], [65, 10], [65, 20], [45, 20]], true),
                Hold([[30, 30], [40, 30], [40, 40], [30, 40]], false),
            ],
        };

        var frame = ExportFramer.Frame(bundle, encoded.ToArray());

        Assert.Single(frame.Labels);
        Assert.Equal((1, 1), (frame.DroppedAtEdge, frame.Unchecked));
        using var painted = SKBitmap.Decode(frame.Image);
        Assert.True(painted.GetPixel(25, 25).Red > 200);
        Assert.InRange(painted.GetPixel(80, 25).Red, 115, 140);
    }

    [Fact]
    public void AHoldCheckedByItself_KeepsItsPixelsAndItsLabel()
    {
        using var red = new SKBitmap(100, 50);
        red.Erase(SKColors.Red);
        using var encoded = SKImage.FromBitmap(red).Encode(SKEncodedImageFormat.Jpeg, 95);
        var bundle = new BundleDocument
        {
            Image = new BundleImage(100, 50, "x", "0", "0", 100, 0),
            Holds = [Hold([[10, 10], [40, 10], [40, 40], [10, 40]], true) with { CheckedBy = BundleCheckedRule.Edited }],
        };

        var frame = ExportFramer.Frame(bundle, encoded.ToArray());

        Assert.Single(frame.Labels);
        using var painted = SKBitmap.Decode(frame.Image);
        Assert.True(painted.GetPixel(25, 25).Red > 200);
        Assert.InRange(painted.GetPixel(80, 25).Red, 115, 140);
    }

    private static BundleHold Hold(double[][] outline, bool isChecked) =>
        new(Guid.NewGuid(), BundleGeometry.Box(outline), outline, null, "Manual", null, "Hand", null, null, null, [], ["added"], isChecked, isChecked ? "area" : null);

    // COCO's column-order runs back to a mask indexed [x, y].
    private static bool[,] Decode(JsonElement rle, int width, int height)
    {
        var mask = new bool[width, height];
        var (index, on) = (0L, false);
        foreach (var count in rle.GetProperty("counts").EnumerateArray().Select(c => c.GetInt64()))
        {
            for (var i = 0L; i < count; i++, index++)
            {
                mask[index / height, index % height] = on;
            }

            on = !on;
        }

        Assert.Equal((long)width * height, index);
        return mask;
    }
}
