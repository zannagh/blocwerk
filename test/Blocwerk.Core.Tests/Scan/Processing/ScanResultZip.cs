// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Blocwerk.Core.Capture.Scan.Processing;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>Builds result zips for a job: the pipeline's files, a matching <c>result.json</c>, and ways to spoil either.</summary>
internal sealed class ScanResultZip(ScanJobDocument job)
{
    public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

    /// <summary>Entries written but not listed in result.json (or listed with other facts, see <see cref="Listing"/>).</summary>
    public Dictionary<string, byte[]> Unlisted { get; } = new(StringComparer.Ordinal);

    /// <summary>Overrides of result.json's listing (name to size and hash), for lies.</summary>
    public Dictionary<string, (long Bytes, string Sha256)> Listing { get; } = new(StringComparer.Ordinal);

    /// <summary>Names listed in result.json but left out of the zip.</summary>
    public List<string> ListedOnly { get; } = [];

    public Func<JsonObject, JsonObject> Result { get; set; } = r => r;

    /// <summary>What a create job's result carries as the model it made (<see cref="ScanResultChecks.CreatedModelFile"/>).</summary>
    public static readonly byte[] CreatedModel = Encoding.UTF8.GetBytes(ScanCreatedModelSample.Json);

    /// <summary>
    /// The pipeline output the importer reads for the job's photos (camera, ortho frame, poses); for a create job also the
    /// model it made.
    /// </summary>
    public static ScanResultZip Pipeline(ScanJobDocument job)
    {
        var zip = new ScanResultZip(job);
        var cameras = new JsonObject();
        foreach (var photo in job.Photos)
        {
            zip.Files[$"photos/{photo.Name}.jpg"] = [4, 5, 6];
            cameras[photo.Name] = JsonNode.Parse("""
                {"camera": {"R": [1,0,0,0,1,0,0,0,1], "t": [0,0,3], "f": 1000, "cx": 1500, "cy": 1000, "k1": 0, "k2": 0, "width": 3000, "height": 2000}}
                """);
        }

        zip.Files["photos/photos.json"] = Encoding.UTF8.GetBytes(new JsonObject { ["photos"] = cameras }.ToJsonString());
        zip.Files["ortho/facets-world.json"] = Encoding.UTF8.GetBytes("""{"model_to_world": [[1,0,0,0],[0,1,0,0],[0,0,1,0],[0,0,0,1]]}""");
        if (job.IsCreate)
        {
            zip.Files[ScanResultChecks.CreatedModelFile] = CreatedModel;
        }

        zip.Files["poses.json"] = Encoding.UTF8.GetBytes($$"""{"scanId": "{{job.ScanId.ToString().ToUpperInvariant()}}", "frames": []}""");
        return zip;
    }

    public static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>Writes the zip to <paramref name="path"/>; answers it.</summary>
    public string Write(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (var (name, bytes) in Files.Concat(Unlisted))
            {
                using var stream = zip.CreateEntry(name).Open();
                stream.Write(bytes);
            }

            using var result = zip.CreateEntry(ScanResultDocument.FileName).Open();
            result.Write(Encoding.UTF8.GetBytes(Document().ToJsonString()));
        }

        return path;
    }

    private JsonObject Document()
    {
        var listed = Files.Select(f => (f.Key, Facts: Listing.TryGetValue(f.Key, out var l) ? l : (f.Value.LongLength, Sha(f.Value))))
            .Concat(ListedOnly.Select(n => (Key: n, Facts: (1L, new string('0', 64)))))
            .Select(f => (JsonNode)new JsonObject { ["name"] = f.Key, ["bytes"] = f.Facts.Item1, ["sha256"] = f.Facts.Item2 });
        return Result(new JsonObject
        {
            ["schema"] = ScanResultDocument.Schema,
            ["jobId"] = job.JobId.ToString().ToUpperInvariant(),
            ["scanId"] = job.ScanId.ToString().ToUpperInvariant(),
            ["model"] = job.IsCreate
                ? new JsonObject { ["sha256"] = Sha(Files.GetValueOrDefault(ScanResultChecks.CreatedModelFile, CreatedModel)) }
                : new JsonObject { ["id"] = job.ModelId.ToString(), ["sha256"] = job.ModelSha256 },
            ["pipelineVersion"] = "scan-process test",
            ["files"] = new JsonArray(listed.ToArray()),
        });
    }
}
