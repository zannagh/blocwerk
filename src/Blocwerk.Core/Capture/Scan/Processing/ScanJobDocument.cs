// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// A scan job's <c>job.json</c> (schema <see cref="Schema"/>, <c>docs/scan-processing.md</c>): what to process, with which
/// model and photos, and who asked for it (the import acts as that person). An update job names the wall's model; a create
/// job (<see cref="IsCreate"/>, for a wall without a model) names none and carries no holds.
/// </summary>
/// <param name="JobId">The job.</param>
/// <param name="ScanId">The scan (the package's <c>scanId</c>).</param>
/// <param name="WallId">The wall.</param>
/// <param name="ModelId">The wall's active model when the job started; null in a create job.</param>
/// <param name="ModelSha256">The SHA-256 of <c>model.json</c> in the bundle; null in a create job.</param>
/// <param name="Photos">The panel photos for the update.</param>
/// <param name="RequestedBy">The admin who started it.</param>
/// <param name="RequestedAt">When.</param>
/// <param name="PlaceByMarkers">The scan is placed by the markers; all that runners without <c>options.placement</c> read.</param>
/// <param name="WallMarkers">The wall's printed-markers setting.</param>
/// <param name="Holds">The wall's holds, to place the scan by; null in a job written before they were sent, and in a create job.</param>
public sealed record ScanJobDocument(
    Guid JobId,
    Guid ScanId,
    Guid WallId,
    Guid? ModelId,
    string? ModelSha256,
    IReadOnlyList<ScanJobPhoto> Photos,
    Guid RequestedBy,
    DateTimeOffset RequestedAt,
    bool PlaceByMarkers = true,
    bool WallMarkers = true,
    ScanJobHolds? Holds = null)
{
    public const string Schema = "blocwerk-scan-job/1";
    public const string FileName = "job.json";
    public const string ModelFile = "model.json";

    /// <summary>The <c>mode</c> of a job that makes a wall's first model from the scan.</summary>
    public const string CreateMode = "create";

    /// <summary>Whether this is a create job: it has no model to place, the runner makes the first one.</summary>
    public bool IsCreate => ModelId is null;

    /// <summary>
    /// The job as it leaves the server: without who started it (sent as an empty id, because runners in use refuse a job
    /// without it) and without the names the photos were uploaded with.
    /// </summary>
    /// <returns>The runner's job.</returns>
    public ScanJobDocument ForRunner() =>
        this with { RequestedBy = Guid.Empty, Photos = Photos.Select(p => p with { Original = null }).ToList() };

    /// <summary>A create job for a wall without a model: no model, no holds, no placement options.</summary>
    public static ScanJobDocument Create(
        Guid jobId, Guid scanId, Guid wallId, IReadOnlyList<ScanJobPhoto> photos, Guid requestedBy, DateTimeOffset requestedAt) =>
        new(jobId, scanId, wallId, null, null, photos, requestedBy, requestedAt);

    public string ToJson()
    {
        var root = new JsonObject
        {
            ["schema"] = Schema,
            ["jobId"] = JobId.ToString(),
            ["scanId"] = ScanId.ToString(),
            ["wallId"] = WallId.ToString(),
        };
        if (IsCreate)
        {
            root["mode"] = CreateMode;
        }
        else
        {
            root["model"] = new JsonObject { ["id"] = ModelId.ToString(), ["file"] = ModelFile, ["sha256"] = ModelSha256 };
        }

        root["photos"] = new JsonArray(Photos.Select(PhotoJson).ToArray());
        root["requestedBy"] = RequestedBy.ToString();
        root["requestedAt"] = RequestedAt.ToString("O", CultureInfo.InvariantCulture);
        if (!IsCreate)
        {
            root["options"] = new JsonObject
            {
                ["placement"] = ScanJobPlacement.Auto, ["wallMarkers"] = WallMarkers, ["placeByMarkers"] = PlaceByMarkers,
            };
            root["holds"] = Holds?.ToJson();
        }

        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>Reads a <c>job.json</c> the server wrote; throws <see cref="InvalidDataException"/> when it is not one.</summary>
    public static ScanJobDocument Parse(string json)
    {
        try
        {
            var root = JsonNode.Parse(json)!.AsObject();
            if ((string?)root["schema"] != Schema)
            {
                throw new InvalidDataException("job.json has an unknown schema.");
            }

            var create = ReadMode(root);
            var model = root["model"] as JsonObject;
            if (create ? model is not null || root.ContainsKey("holds") : model is null)
            {
                throw new InvalidDataException(create ? "job.json of a create job names a model or holds." : "job.json has no model.");
            }

            var photos = root["photos"]!.AsArray().Select(p => new ScanJobPhoto(
                (string)p!["file"]!, (string)p["name"]!, (int)p["col"]!, (int)p["row"]!, (string?)p["original"])).ToList();
            return new ScanJobDocument(
                Guid.Parse((string)root["jobId"]!),
                Guid.Parse((string)root["scanId"]!),
                Guid.Parse((string)root["wallId"]!),
                model is null ? null : Guid.Parse((string)model["id"]!),
                model is null ? null : (string)model["sha256"]!,
                photos,
                Guid.Parse((string)root["requestedBy"]!),
                DateTimeOffset.Parse((string)root["requestedAt"]!, CultureInfo.InvariantCulture),
                (bool?)root["options"]?["placeByMarkers"] ?? true,
                (bool?)root["options"]?["wallMarkers"] ?? true,
                ScanJobHolds.Parse(root["holds"]));
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException or NullReferenceException or ArgumentException)
        {
            throw new InvalidDataException("job.json cannot be read.", ex);
        }
    }

    private static JsonNode PhotoJson(ScanJobPhoto photo)
    {
        var json = new JsonObject { ["file"] = photo.File, ["name"] = photo.Name, ["col"] = photo.Col, ["row"] = photo.Row };
        if (photo.Original is { } original)
        {
            json["original"] = original;
        }

        return json;
    }

    /// <summary>Whether <c>mode</c> says create; absent or null is an update, any other value is refused.</summary>
    private static bool ReadMode(JsonObject root) => root["mode"] switch
    {
        null => false,
        JsonValue v when v.TryGetValue<string>(out var mode) && mode == CreateMode => true,
        _ => throw new InvalidDataException("job.json has an unknown mode."),
    };
}
