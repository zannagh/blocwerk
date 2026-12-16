// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using System.Text.Json.Nodes;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>A result zip's <c>result.json</c> (schema <see cref="Schema"/>, <c>docs/scan-processing.md</c>).</summary>
/// <param name="JobId">The job it answers.</param>
/// <param name="ScanId">The scan it was made from.</param>
/// <param name="ModelId">The model it was placed on; null when not given (a create job's model is new and has no id yet).</param>
/// <param name="ModelSha256">
/// That model's <c>model.json</c> hash; in a create job's result the hash of the model it made, as listed for its zip entry.
/// </param>
/// <param name="PipelineVersion">What made it.</param>
/// <param name="Files">Every file of the zip but <c>result.json</c>.</param>
/// <param name="Placement">How the scan was placed and how good that is; null when the runner did not say (older runners).</param>
public sealed record ScanResultDocument(
    Guid JobId,
    Guid ScanId,
    Guid? ModelId,
    string ModelSha256,
    string PipelineVersion,
    IReadOnlyList<ScanResultFile> Files,
    ScanPlacementReport? Placement = null)
{
    public const string Schema = "blocwerk-scan-result/1";
    public const string FileName = "result.json";
    public const int MaxPipelineVersion = 200;

    /// <summary>Reads <c>result.json</c>; throws <see cref="InvalidDataException"/> with the reason when it is not one.</summary>
    public static ScanResultDocument Parse(string json)
    {
        JsonObject root;
        try
        {
            root = JsonNode.Parse(json)?.AsObject() ?? throw new InvalidDataException("result.json is empty.");
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            throw new InvalidDataException("result.json is not readable JSON.", ex);
        }

        Require(Text(root, "schema") == Schema, $"result.json's schema is not {Schema}.");
        var model = root["model"] as JsonObject ?? throw new InvalidDataException("result.json has no model.");
        var version = Text(root, "pipelineVersion");
        Require(!string.IsNullOrWhiteSpace(version) && version.Length <= MaxPipelineVersion, "result.json's pipelineVersion is missing or too long.");
        var files = root["files"] as JsonArray ?? throw new InvalidDataException("result.json has no files list.");
        return new ScanResultDocument(
            Id(root, "jobId"), Id(root, "scanId"), model["id"] is null ? null : Id(model, "id"), Hash(model, "sha256", "model.sha256"), version!, files.Select(File).ToList(),
            ScanPlacementReport.Parse(root["placement"]));
    }

    private static ScanResultFile File(JsonNode? node)
    {
        var entry = node as JsonObject ?? throw new InvalidDataException("result.json lists a file that is not an object.");
        var name = Text(entry, "name");
        Require(!string.IsNullOrEmpty(name), "result.json lists a file without a name.");
        var bytes = entry["bytes"] is JsonValue v && v.TryGetValue<long>(out var b) && b >= 0
            ? b
            : throw new InvalidDataException($"result.json gives {name} no size.");
        return new ScanResultFile(name!, bytes, Hash(entry, "sha256", name!));
    }

    /// <summary>A uuid; any case (the app writes upper case, the server lower case).</summary>
    private static Guid Id(JsonObject node, string key) =>
        Guid.TryParse(Text(node, key), out var id) ? id : throw new InvalidDataException($"result.json's {key} is not a uuid.");

    private static string Hash(JsonObject node, string key, string what)
    {
        var hash = Text(node, key)?.ToLowerInvariant();
        Require(hash is { Length: 64 } && hash.All(Uri.IsHexDigit), $"result.json's SHA-256 of {what} is not 64 hex digits.");
        return hash!;
    }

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
