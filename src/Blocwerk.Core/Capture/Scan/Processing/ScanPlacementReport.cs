// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.Json.Nodes;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// How a scan was placed and how good the placement is: <c>result.json</c>'s <c>placement</c> block
/// (<c>docs/scan-processing.md</c>, "The placement report"). Older runners leave it out; then a scan has no report.
/// </summary>
/// <param name="Method"><see cref="Holds"/>, <see cref="Markers"/> or, for a create job, <see cref="Scan"/>.</param>
/// <param name="AccuracyMm">The one accuracy figure in millimetres; null when not given (a reference scan has none).</param>
/// <param name="Grade"><see cref="Good"/>, <see cref="Fair"/>, <see cref="Poor"/> or <see cref="Reference"/>.</param>
/// <param name="Warnings">Short codes of what lowered the grade; unknown codes are kept.</param>
/// <param name="Tips">Short codes of advice for a better scan next time; unknown codes are kept.</param>
/// <param name="SizeVsModel">The scan's size against the stored model; null when not measured.</param>
public sealed record ScanPlacementReport(
    string Method, double? AccuracyMm, string Grade, IReadOnlyList<string> Warnings, IReadOnlyList<string> Tips, ScanSizeVsModel? SizeVsModel)
{
    public const string Holds = "holds";
    public const string Markers = "markers";
    public const string Scan = "scan";
    public const string Good = "good";
    public const string Fair = "fair";
    public const string Poor = "poor";
    public const string Reference = "reference";

    /// <summary>The most warnings or tips one report may carry.</summary>
    public const int MaxCodes = 20;

    /// <summary>The longest warning or tip code.</summary>
    public const int MaxCodeLength = 80;

    private static readonly string[] Methods = [Holds, Markers, Scan];
    private static readonly string[] Grades = [Good, Fair, Poor, Reference];

    /// <summary>
    /// Reads the block; null when it is absent or null. Throws <see cref="InvalidDataException"/> with the reason when it does
    /// not have the contract's shape.
    /// </summary>
    public static ScanPlacementReport? Parse(JsonNode? node)
    {
        if (node is null)
        {
            return null;
        }

        var block = node as JsonObject ?? throw new InvalidDataException("result.json's placement is not an object.");
        var method = Text(block, "method");
        Require(method is not null && Methods.Contains(method), $"result.json's placement.method is not one of {string.Join(", ", Methods)}.");
        var grade = Text(block, "grade");
        Require(grade is not null && Grades.Contains(grade), $"result.json's placement.grade is not one of {string.Join(", ", Grades)}.");
        var accuracy = OptionalNumber(block, "accuracyMm", "placement.accuracyMm");
        Require(accuracy is null or >= 0, "result.json's placement.accuracyMm is negative.");
        return new ScanPlacementReport(
            method!, accuracy, grade!, Codes(block, "warnings"), Codes(block, "tips"), Size(block["sizeVsModel"]));
    }

    /// <summary>A report as stored with its scan; null for null or anything unreadable (a report is information, never a reason to fail).</summary>
    public static ScanPlacementReport? FromStored(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        try
        {
            return Parse(JsonNode.Parse(json));
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>The report in the contract's shape, as stored with its scan.</summary>
    public string ToJson()
    {
        var block = new JsonObject
        {
            ["method"] = Method,
            ["accuracyMm"] = AccuracyMm,
            ["grade"] = Grade,
            ["warnings"] = new JsonArray(Warnings.Select(w => (JsonNode)JsonValue.Create(w)).ToArray()),
            ["tips"] = new JsonArray(Tips.Select(t => (JsonNode)JsonValue.Create(t)).ToArray()),
        };
        if (SizeVsModel is { } size)
        {
            block["sizeVsModel"] = new JsonObject
            {
                ["scale"] = size.Scale,
                ["widthMm"] = Pair(size.WidthMm),
                ["heightMm"] = Pair(size.HeightMm),
            };
        }

        return block.ToJsonString();
    }

    private static ScanSizeVsModel? Size(JsonNode? node)
    {
        if (node is null)
        {
            return null;
        }

        var size = node as JsonObject ?? throw new InvalidDataException("result.json's placement.sizeVsModel is not an object.");
        var scale = OptionalNumber(size, "scale", "placement.sizeVsModel.scale");
        Require(scale is > 0, "result.json's placement.sizeVsModel.scale is missing or not above 0.");
        return new ScanSizeVsModel(scale!.Value, Pair(size, "widthMm"), Pair(size, "heightMm"));
    }

    /// <summary>A [stored, scan] pair of millimetres, or null when absent.</summary>
    private static IReadOnlyList<double>? Pair(JsonObject node, string key)
    {
        if (node[key] is null)
        {
            return null;
        }

        var values = node[key] is JsonArray array ? array.Select(Number).ToList() : null;
        Require(values is { Count: 2 } && values.All(v => v is not null), $"result.json's placement.sizeVsModel.{key} is not a pair of numbers [stored, scan].");
        return values!.Select(v => v!.Value).ToList();
    }

    private static JsonArray? Pair(IReadOnlyList<double>? pair) =>
        pair is null ? null : new JsonArray(pair.Select(v => (JsonNode)JsonValue.Create(v)).ToArray());

    private static IReadOnlyList<string> Codes(JsonObject node, string key)
    {
        if (node[key] is null)
        {
            return [];
        }

        // Information only: never refuse a result over it. Clean it instead.
        var array = node[key] as JsonArray ?? throw new InvalidDataException($"result.json's placement.{key} is not a list of strings.");
        var codes = array.Select(c => c is JsonValue v && v.TryGetValue<string>(out var s) ? s : null).ToList();
        Require(codes.All(c => c is not null), $"result.json's placement.{key} is not a list of strings.");
        return codes
            .Select(c => c!.Trim())
            .Where(c => c.Length > 0)
            .Take(MaxCodes)
            .Select(c => c.Length <= MaxCodeLength ? c : string.Concat(c.AsSpan(0, MaxCodeLength - 1), "…"))
            .ToList();
    }

    private static double? OptionalNumber(JsonObject node, string key, string what)
    {
        if (node[key] is null)
        {
            return null;
        }

        return Number(node[key]) ?? throw new InvalidDataException($"result.json's {what} is not a number.");
    }

    private static double? Number(JsonNode? node) =>
        node is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue<double>(out var d) && double.IsFinite(d) ? d : null;

    private static string? Text(JsonObject node, string key) =>
        node[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static void Require(bool ok, string reason)
    {
        if (!ok)
        {
            throw new InvalidDataException(reason);
        }
    }
}
