// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.IO.Compression;
using System.Text.Json.Nodes;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>
/// A scan of a wall without a 3D model starts a create job: <c>job.json</c> with <c>mode: create</c>, no model, no holds and
/// no placement options, in a bundle without <c>model.json</c>. A wall with a model still gets an update job.
/// </summary>
public class ScanCreateJobTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task Start_OnAWallWithoutAModel_QueuesACreateJob_WhoseBundleIsJobJsonAlone()
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h, uploads: new ScanUploadOptions { CreateEnabled = true });
        var scanId = await p.ReceivePhotoScanAsync(withModel: false);

        var jobId = await p.Service.StartAsync(h.WallId, scanId, null, None);

        var job = await p.JobAsync(jobId);
        Assert.Equal((GpuJobKind.ProcessScan, GpuJobStatus.Queued, Guid.Empty), (job.Kind, job.Status, job.GeometryModelId));
        using var zip = ZipFile.OpenRead(p.Scans.Files.ResolvePhysicalPath(job.BundlePath)!);
        Assert.Equal([ScanJobDocument.FileName], zip.Entries.Select(e => e.FullName));
        using var reader = new StreamReader(zip.GetEntry(ScanJobDocument.FileName)!.Open());
        var raw = JsonNode.Parse(await reader.ReadToEndAsync())!.AsObject();
        Assert.Equal("create", (string?)raw["mode"]);
        Assert.False(raw.ContainsKey("model") || raw.ContainsKey("holds") || raw.ContainsKey("options"));
        var document = ScanJobBundle.Read(p.Scans.Files, job.BundlePath);
        Assert.True(document.IsCreate);
        Assert.Equal((jobId, scanId, h.WallId, (Guid?)null, h.Owner.Id), (document.JobId, document.ScanId, document.WallId, document.ModelId, document.RequestedBy));
        Assert.Equal([new ScanJobPhoto(ScanPhotoPackage.Placed, "p01", 1, -2)], document.Photos);
        Assert.Equal(WallCaptureStatus.ProcessingQueued, (await p.CaptureAsync(scanId)).Status);
    }

    [Fact]
    public async Task Start_OnAWallWithoutAModel_IsRefusedWhileCreateIsOff_AndNothingIsQueued()
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h);
        var scanId = await p.ReceivePhotoScanAsync(withModel: false);

        var refused = await Assert.ThrowsAsync<ScanUploadException>(() => p.Service.StartAsync(h.WallId, scanId, null, None));
        var info = await p.Service.GetInfoAsync(h.WallId, scanId, None);

        Assert.Equal(ScanUploadException.Conflict, refused.StatusCode);
        Assert.Equal(WallScanProcessService.NoModelRefusal, refused.Message);
        Assert.Contains("no 3D model", refused.Message);
        Assert.Equal((false, WallScanProcessService.NoModelRefusal), (info.HasActiveModel, info.Blocked));
        Assert.Equal(WallCaptureStatus.Received, (await p.CaptureAsync(scanId)).Status);
        await using var db = h.CreateContext();
        Assert.Empty(db.GpuJobs);
    }

    [Fact]
    public void CreateEnabled_IsOffByDefault_AndOnlyATrueSettingSwitchesItOn()
    {
        Assert.False(new ScanUploadOptions().CreateEnabled);
        Assert.False(ScanUploadOptions.Bind(Config(null)).CreateEnabled);
        Assert.False(ScanUploadOptions.Bind(Config("yes")).CreateEnabled);
        Assert.True(ScanUploadOptions.Bind(Config("true")).CreateEnabled);
    }

    private static Microsoft.Extensions.Configuration.IConfiguration Config(string? value) =>
        new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(value is null ? [] : [new KeyValuePair<string, string?>("Blocwerk:Scan:CreateEnabled", value)])
            .Build();

    [Fact]
    public async Task Start_OnAWallWithAModel_StillQueuesAnUpdateJob()
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h);
        var scanId = await p.ReceivePhotoScanAsync();

        var job = await p.JobAsync(await p.Service.StartAsync(h.WallId, scanId, null, None));

        Assert.NotEqual(Guid.Empty, job.GeometryModelId);
        Assert.False(ScanJobBundle.Read(p.Scans.Files, job.BundlePath).IsCreate);
    }

    [Fact]
    public void ACreateJobJson_ReadsBack_AndAnUpdateJobJsonIsUnchanged()
    {
        var photos = new[] { new ScanJobPhoto("photos/p01.heic", "p01", 0, 0) };
        var create = ScanJobDocument.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), photos, Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        var update = new ScanJobDocument(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new string('a', 64), photos, Guid.NewGuid(), DateTimeOffset.UnixEpoch);

        var createBack = ScanJobDocument.Parse(create.ToJson());
        var updateJson = JsonNode.Parse(update.ToJson())!.AsObject();

        Assert.Equal((create.JobId, (Guid?)null, (string?)null, true), (createBack.JobId, createBack.ModelId, createBack.ModelSha256, createBack.IsCreate));
        Assert.Equal(update with { Photos = photos }, ScanJobDocument.Parse(update.ToJson()) with { Photos = photos });
        Assert.False(updateJson.ContainsKey("mode"));
        Assert.Equal(update.ModelId.ToString(), (string?)updateJson["model"]!["id"]);
    }

    [Theory]
    [InlineData("unknown-mode", "unknown mode")]
    [InlineData("create-with-model", "names a model or holds")]
    [InlineData("create-with-holds", "names a model or holds")]
    [InlineData("create-with-null-holds", "names a model or holds")]
    [InlineData("update-without-model", "has no model")]
    public void AJobJsonThatBreaksTheModeRules_IsRefused(string spoil, string reason)
    {
        var photos = new[] { new ScanJobPhoto("photos/p01.heic", "p01", 0, 0) };
        var json = JsonNode.Parse(ScanJobDocument.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), photos, Guid.NewGuid(), DateTimeOffset.UnixEpoch).ToJson())!.AsObject();
        var model = new JsonObject { ["id"] = Guid.NewGuid().ToString(), ["file"] = "model.json", ["sha256"] = new string('a', 64) };
        switch (spoil)
        {
            case "unknown-mode": json["mode"] = "rebuild"; break;
            case "create-with-model": json["model"] = model; break;
            case "create-with-holds": json["holds"] = new JsonObject { ["generation"] = 1, ["items"] = new JsonArray() }; break;
            case "create-with-null-holds": json["holds"] = null; break;
            default: json.Remove("mode"); break;
        }

        Assert.Contains(reason, Assert.Throws<InvalidDataException>(() => ScanJobDocument.Parse(json.ToJsonString())).Message);
    }
}
