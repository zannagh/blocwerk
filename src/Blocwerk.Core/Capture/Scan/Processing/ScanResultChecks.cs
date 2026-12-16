// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// The checks of a result against the job it answers: ids and model (<c>result.json</c>), the copies of the job's bundle a
/// result packed by hand may carry (<c>job.json</c>, <c>model.json</c>), the scan the poses name and the job's photos. Ids
/// are compared as uuids, so their case does not matter. Each refusal says what to fix.
/// </summary>
public static class ScanResultChecks
{
    /// <summary>Where a create job's result carries the model it made (<c>model.sha256</c> is that entry's hash).</summary>
    public const string CreatedModelFile = "place/model.json";

    /// <summary>
    /// <c>result.json</c> answers this job, of this scan, on this model. A create job's result names no model id (its model is
    /// new) and gives the hash of the model it made, which must be its listed <see cref="CreatedModelFile"/>.
    /// </summary>
    public static void MatchJob(ScanResultDocument result, ScanJobDocument job)
    {
        Require(result.JobId == job.JobId, $"result.json is for job {result.JobId}, not for this scan's job {job.JobId}.");
        Require(result.ScanId == job.ScanId, $"result.json is for scan {result.ScanId}, not for scan {job.ScanId}.");
        var methodRefusal = job.IsCreate
            ? "result.json's placement.method must be 'scan' for a job that makes the wall's first model."
            : "result.json's placement.method is 'scan', but this job updates the wall's existing model.";
        Require(result.Placement is null || (result.Placement.Method == ScanPlacementReport.Scan) == job.IsCreate, methodRefusal);
        if (job.IsCreate)
        {
            Require(result.ModelId is null, "result.json names a 3D model id, but this job makes the wall's first model; leave model.id out.");
            Require(
                result.Files.Any(f => f.Name == CreatedModelFile && f.Sha256 == result.ModelSha256),
                $"result.json's model.sha256 is not the SHA-256 of {CreatedModelFile} in its files; a create job's result carries the model it made there.");
            return;
        }

        Require(
            result.ModelId == job.ModelId && result.ModelSha256 == job.ModelSha256,
            "result.json names another 3D model than the job (model id or SHA-256 differ); process with the job's model.json.");
    }

    /// <summary>A copy of the job's <c>job.json</c> or <c>model.json</c> in the result is the job's own.</summary>
    public static void MatchBundleCopy(string name, byte[] bytes, ScanJobDocument job)
    {
        if (name == ScanJobDocument.ModelFile)
        {
            Require(!job.IsCreate, "The result has a model.json copy, but this job makes the wall's first model and its bundle has none.");
            Require(
                Convert.ToHexStringLower(SHA256.HashData(bytes)) == job.ModelSha256,
                "model.json in the result is not the model this job was made with (its SHA-256 differs); pack the job's own model.json, byte for byte.");
            return;
        }

        ScanJobDocument copy;
        try
        {
            copy = ScanJobDocument.Parse(Encoding.UTF8.GetString(bytes));
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException($"job.json in the result cannot be read: {ex.Message}", ex);
        }

        Require(copy.JobId == job.JobId && copy.ScanId == job.ScanId, "job.json in the result is not this scan's current job.");
        var theirs = copy.Photos.Select(p => p.Name).Order(StringComparer.Ordinal).ToList();
        var ours = job.Photos.Select(p => p.Name).Order(StringComparer.Ordinal).ToList();
        Require(
            theirs.SequenceEqual(ours, StringComparer.Ordinal),
            $"job.json in the result names the photos {Names(theirs)}; the job's photos (the package's photo names) are {Names(ours)}.");
    }

    /// <summary>The unpacked result's poses are of the job's scan, and it has every photo of the job with a camera.</summary>
    public static void MatchFolder(string folder, ScanJobDocument job)
    {
        var poses = Path.Combine(folder, "poses.json");
        if (File.Exists(poses))
        {
            Require(PosesScan(poses) == job.ScanId, $"poses.json is not of scan {job.ScanId}.");
        }

        if (job.Photos.Count == 0)
        {
            return;
        }

        Require(File.Exists(Path.Combine(folder, "photos", "photos.json")), "The result has no photos/photos.json with the photos' cameras.");
        foreach (var photo in job.Photos)
        {
            Require(
                File.Exists(Path.Combine(folder, "photos", photo.Name + ".jpg")),
                $"The result has no photos/{photo.Name}.jpg for the job's photo {photo.File}.");
        }
    }

    private static Guid? PosesScan(string path)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("scanId", out var id)
                   && id.ValueKind == JsonValueKind.String && Guid.TryParse(id.GetString(), out var scan)
                ? scan
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Names(IReadOnlyCollection<string> names) => names.Count == 0 ? "(none)" : string.Join(", ", names);

    private static void Require(bool ok, string reason)
    {
        if (!ok)
        {
            throw new InvalidDataException(reason);
        }
    }
}
