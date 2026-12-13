// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// A scan job's <c>job.json</c> (schema <see cref="Schema"/>, <c>docs/scan-processing.md</c>): what to process, with which
/// model and photos, and who asked for it (the import acts as that person).
/// </summary>
/// <param name="JobId">The job.</param>
/// <param name="ScanId">The scan (the package's <c>scanId</c>).</param>
/// <param name="WallId">The wall.</param>
/// <param name="ModelId">The wall's active model when the job started.</param>
/// <param name="ModelSha256">The SHA-256 of <c>model.json</c> in the bundle.</param>
/// <param name="Photos">The panel photos for the update.</param>
/// <param name="RequestedBy">The admin who started it.</param>
/// <param name="RequestedAt">When.</param>
/// <param name="PlaceByMarkers">The scan is placed by the markers; all that runners without <c>options.placement</c> read.</param>
/// <param name="WallMarkers">The wall's printed-markers setting.</param>
/// <param name="Holds">The wall's holds, to place the scan by; null in a job written before they were sent.</param>
public sealed record ScanJobDocument(
    Guid JobId,
    Guid ScanId,
    Guid WallId,
    Guid ModelId,
    string ModelSha256,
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

    public string ToJson() => new JsonObject
    {
        ["schema"] = Schema,
        ["jobId"] = JobId.ToString(),
        ["scanId"] = ScanId.ToString(),
        ["wallId"] = WallId.ToString(),
        ["model"] = new JsonObject { ["id"] = ModelId.ToString(), ["file"] = ModelFile, ["sha256"] = ModelSha256 },
        ["photos"] = new JsonArray(Photos.Select(p => (JsonNode)new JsonObject
        {
            ["file"] = p.File, ["name"] = p.Name, ["col"] = p.Col, ["row"] = p.Row,
        }).ToArray()),
        ["requestedBy"] = RequestedBy.ToString(),
        ["requestedAt"] = RequestedAt.ToString("O", CultureInfo.InvariantCulture),
        ["options"] = new JsonObject
        {
            ["placement"] = ScanJobPlacement.Auto, ["wallMarkers"] = WallMarkers, ["placeByMarkers"] = PlaceByMarkers,
        },
        ["holds"] = Holds?.ToJson(),
    }.ToJsonString(new JsonSerializerOptions { WriteIndented = true });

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

            var model = root["model"]!.AsObject();
            var photos = root["photos"]!.AsArray().Select(p => new ScanJobPhoto(
                (string)p!["file"]!, (string)p["name"]!, (int)p["col"]!, (int)p["row"]!)).ToList();
            return new ScanJobDocument(
                Guid.Parse((string)root["jobId"]!),
                Guid.Parse((string)root["scanId"]!),
                Guid.Parse((string)root["wallId"]!),
                Guid.Parse((string)model["id"]!),
                (string)model["sha256"]!,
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
}
