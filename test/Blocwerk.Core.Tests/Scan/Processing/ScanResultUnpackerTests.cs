// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text;
using System.Text.Json.Nodes;
using Blocwerk.Core.Capture.Scan.Processing;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>The result check: what a runner or an admin may hand back for a scan job, and each refusal's reason.</summary>
public sealed class ScanResultUnpackerTests : IDisposable
{
    private const string Model = "{\"segments\":[]}";

    private static readonly ScanJobDocument Job = new(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), ScanJobBundle.ModelSha256(Model),
        [new ScanJobPhoto("photos/IMG_5230.HEIC", "IMG_5230", 0, 0)], Guid.NewGuid(), DateTimeOffset.UtcNow);

    private readonly string dir = Path.Combine(Path.GetTempPath(), "bwk-scan-result", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task AGoodResult_IsUnpacked_WithUpperCaseIds_AndTheJobsBundleCopiesBesideIt()
    {
        var zip = ScanResultZip.Pipeline(Job);
        zip.Unlisted[ScanJobDocument.FileName] = Encoding.UTF8.GetBytes(Job.ToJson());
        zip.Unlisted[ScanJobDocument.ModelFile] = Encoding.UTF8.GetBytes(Model);

        var result = await ScanResultUnpacker.UnpackAsync(zip.Write(Zip()), Out(), Job, CancellationToken.None);

        Assert.Equal((Job.JobId, Job.ScanId), (result.JobId, result.ScanId));
        Assert.True(File.Exists(Path.Combine(Out(), "photos", "IMG_5230.jpg")));
        Assert.False(File.Exists(Path.Combine(Out(), ScanJobDocument.ModelFile)));
    }

    [Theory]
    [InlineData("other-job", "result.json is for job")]
    [InlineData("other-model", "result.json names another 3D model than the job")]
    [InlineData("schema", "result.json's schema is not blocwerk-scan-result/1.")]
    [InlineData("no-version", "result.json's pipelineVersion is missing or too long.")]
    public async Task AResultJsonThatDoesNotAnswerTheJob_IsRefused(string spoil, string reason)
    {
        var zip = ScanResultZip.Pipeline(Job);
        zip.Result = r =>
        {
            switch (spoil)
            {
                case "other-job": r["jobId"] = Guid.NewGuid().ToString(); break;
                case "other-model": r["model"]!["sha256"] = new string('a', 64); break;
                case "schema": r["schema"] = "blocwerk-scan-result/2"; break;
                default: r.Remove("pipelineVersion"); break;
            }

            return r;
        };

        await RefusedAsync(zip, reason);
    }

    [Theory]
    [InlineData("notes.txt", "The entry notes.txt is not part of a scan result.")]
    [InlineData("secrets/key.txt", "The entry secrets/key.txt is not in a folder a scan result may have.")]
    [InlineData("ortho/../../escape.jpg", "The entry ortho/../../escape.jpg has a name the result may not use.")]
    [InlineData("ortho/extra.jpg", "The entry ortho/extra.jpg is not listed in result.json.")]
    public async Task AnEntryNotTaken_IsRefused(string name, string reason)
    {
        var zip = ScanResultZip.Pipeline(Job);
        zip.Unlisted[name] = [1, 2, 3];

        await RefusedAsync(zip, reason);
    }

    [Fact]
    public async Task AFileWhoseHashOrSizeDiffers_OrIsMissing_IsRefused()
    {
        var hash = ScanResultZip.Pipeline(Job);
        hash.Listing["ortho/facets-world.json"] = (hash.Files["ortho/facets-world.json"].LongLength, new string('0', 64));
        var size = ScanResultZip.Pipeline(Job);
        size.Listing["poses.json"] = (3, ScanResultZip.Sha(size.Files["poses.json"]));
        var missing = ScanResultZip.Pipeline(Job);
        missing.ListedOnly.Add("cloud/point-cloud.ply");

        await RefusedAsync(hash, "ortho/facets-world.json does not match its SHA-256 in result.json.");
        await RefusedAsync(size, "poses.json is larger than result.json says.");
        await RefusedAsync(missing, "result.json lists cloud/point-cloud.ply, which the zip does not have.");
    }

    [Fact]
    public async Task APackedCopyOfAnotherModelOrJob_IsRefused_WithWhatToFix()
    {
        var model = ScanResultZip.Pipeline(Job);
        model.Unlisted[ScanJobDocument.ModelFile] = Encoding.UTF8.GetBytes(Model + " ");
        var photos = ScanResultZip.Pipeline(Job);
        photos.Unlisted[ScanJobDocument.FileName] = Encoding.UTF8.GetBytes(
            (Job with { Photos = [new ScanJobPhoto("photos/IMG_5230.HEIC", "img_5230", 0, 0)] }).ToJson());

        await RefusedAsync(model, "model.json in the result is not the model this job was made with (its SHA-256 differs); pack the job's own model.json, byte for byte.");
        await RefusedAsync(photos, "job.json in the result names the photos img_5230; the job's photos (the package's photo names) are IMG_5230.");
    }

    [Fact]
    public async Task AResultWithoutAJobPhoto_OrOfAnotherScan_IsRefused()
    {
        var photo = ScanResultZip.Pipeline(Job);
        photo.Files.Remove("photos/IMG_5230.jpg");
        var poses = ScanResultZip.Pipeline(Job);
        poses.Files["poses.json"] = Encoding.UTF8.GetBytes($$"""{"scanId": "{{Guid.NewGuid()}}"}""");

        await RefusedAsync(photo, "The result has no photos/IMG_5230.jpg for the job's photo photos/IMG_5230.HEIC.");
        await RefusedAsync(poses, $"poses.json is not of scan {Job.ScanId}.");
    }

    private async Task RefusedAsync(ScanResultZip zip, string reason)
    {
        var refused = await Assert.ThrowsAsync<InvalidDataException>(
            () => ScanResultUnpacker.UnpackAsync(zip.Write(Zip()), Out(), Job, CancellationToken.None));

        Assert.StartsWith(reason, refused.Message);
        Assert.False(Directory.Exists(Out()));
    }

    private string Zip() => Path.Combine(dir, $"{Guid.NewGuid():N}.zip");

    private string Out() => Path.Combine(dir, "out");
}
