// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.IO.Compression;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Runners;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>"Process this scan": the job and its small bundle, the scan's state, and who may start it when.</summary>
public class ScanProcessStartTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task Start_QueuesAScanJob_WithJobJsonAndTheActiveModel_AndTheScanWaits()
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h);
        var scanId = await p.ReceivePhotoScanAsync();

        var jobId = await p.Service.StartAsync(h.WallId, scanId, null, None);

        var job = await p.JobAsync(jobId);
        Assert.Equal((GpuJobKind.ProcessScan, GpuJobStatus.Queued, scanId, h.WallId), (job.Kind, job.Status, job.CaptureId, job.WallId));
        var document = ScanJobBundle.Read(p.Scans.Files, job.BundlePath);
        Assert.Equal((jobId, scanId, h.WallId, job.GeometryModelId, Guid.Empty), (document.JobId, document.ScanId, document.WallId, document.ModelId, document.RequestedBy));
        Assert.Equal(h.Owner.Id, new ScanJobFiles(p.Scans.Files).Read(job).RequestedBy);
        Assert.Equal([new ScanJobPhoto(ScanPhotoPackage.Placed, "p01", 1, -2)], document.Photos);
        Assert.Equal([new ScanJobPhoto(ScanPhotoPackage.Placed, "p01", 1, -2, ScanPhotoPackage.Placed)], new ScanJobFiles(p.Scans.Files).Read(job).Photos);
        using var zip = ZipFile.OpenRead(p.Scans.Files.ResolvePhysicalPath(job.BundlePath)!);
        using var model = new StreamReader(zip.GetEntry(ScanJobDocument.ModelFile)!.Open());
        var modelJson = await model.ReadToEndAsync();
        Assert.Equal(ScanProcessScenario.ModelJson, modelJson);
        Assert.Equal(ScanJobBundle.ModelSha256(modelJson), document.ModelSha256);
        Assert.Equal(job.BundleSha256, await RunnerBundle.Sha256Async(p.Scans.Files.ResolvePhysicalPath(job.BundlePath)!, None));
        var capture = await p.CaptureAsync(scanId);
        Assert.Equal((WallCaptureStatus.ProcessingQueued, WallScanProcessService.QueuedStage), (capture.Status, capture.Stage));
        Assert.Equal(ScanUploadState.Received, (await p.Scans.Service.GetAsync(h.WallId, scanId, None)).Status);
    }

    [Fact]
    public async Task NoRunner_ClaimsAScanJob_NotOneWithoutCapabilities_NorASplatOrSharedOne()
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h);
        var scanId = await p.ReceivePhotoScanAsync();
        await p.Service.StartAsync(h.WallId, scanId, null, None);
        await using var db = h.CreateContext();
        var runners = new[] { (string?)null, "splat", "splat,textures,detect-holds,register-panels,splat-prepare,splat-finish" }
            .Select(c => new GpuRunner { Name = c ?? "old", OwnerUserId = h.Owner.Id, KeyHash = Guid.NewGuid().ToString("N"), KeyPrefix = "bwr_x", Capabilities = c, LastSeenAt = p.Clock.GetUtcNow() })
            .ToList();
        db.GpuRunners.AddRange(runners);
        db.GpuRunnerWalls.AddRange(runners.Select(r => new GpuRunnerWall { RunnerId = r.Id, WallId = h.WallId }));
        await db.SaveChangesAsync();

        foreach (var runner in runners)
        {
            Assert.Null(await p.Queue.TryClaimAsync(runner, "ultra", None));
        }

        Assert.False(RunnerCapabilities.Allows(null, GpuJobKind.ProcessScan));
        Assert.False(RunnerCapabilities.Allows("splat", GpuJobKind.ProcessScan));
        Assert.True(RunnerCapabilities.Allows("process-scan", GpuJobKind.ProcessScan));
        Assert.Equal("process-scan", RunnerCapabilities.KindName(GpuJobKind.ProcessScan));
    }

    [Fact]
    public async Task Start_WithCreateOn_IsNotBlockedWithoutAnActiveModel_ButIsWhileAnotherUpdateIsOpen()
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h, uploads: new ScanUploadOptions { CreateEnabled = true });
        var scanId = await p.ReceivePhotoScanAsync(withModel: false);

        var noModel = await p.Service.GetInfoAsync(h.WallId, scanId, None);
        await using (var db = h.CreateContext())
        {
            db.WallGeometryModels.Add(new WallGeometryModel { WallId = h.WallId, Json = "{}", Source = "test", IsActive = true });
            db.WallRefreshes.Add(new WallRefresh { WallId = h.WallId, CreatedByUserId = h.Owner.Id, Status = WallRefreshStatus.ReadyToApply });
            await db.SaveChangesAsync();
        }

        var open = await Assert.ThrowsAsync<ScanUploadException>(() => p.Service.StartAsync(h.WallId, scanId, null, None));
        var info = await p.Service.GetInfoAsync(h.WallId, scanId, None);

        Assert.Equal((false, (string?)null), (noModel.HasActiveModel, noModel.Blocked));
        Assert.Equal(ScanUploadException.Conflict, open.StatusCode);
        Assert.Equal("Another update of this wall is open. Finish or discard it first.", open.Message);
        Assert.Equal((true, true, open.Message), (info.HasActiveModel, info.OpenUpdate, info.Blocked));
        Assert.Equal(WallCaptureStatus.Received, (await p.CaptureAsync(scanId)).Status);
    }

    [Fact]
    public async Task AModerator_MayNotStart_ButTheOwnerAndAWallAdminMay_AndASecondStartIsRefused()
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h);
        var scanId = await p.ReceivePhotoScanAsync();
        var moderator = await h.AddMemberAsync("mod", WallRole.Moderator);
        var admin = await h.AddMemberAsync("adm", WallRole.Admin);

        h.ActingUser = moderator;
        Assert.False(await p.Service.MayProcessAsync(h.WallId, None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => p.Service.StartAsync(h.WallId, scanId, null, None));
        h.ActingUser = admin;
        Assert.True(await p.Service.MayProcessAsync(h.WallId, None));
        var jobId = await p.Service.StartAsync(h.WallId, scanId, null, None);
        var again = await Assert.ThrowsAsync<ScanUploadException>(() => p.Service.StartAsync(h.WallId, scanId, null, None));

        Assert.Equal(admin.Id, new ScanJobFiles(p.Scans.Files).Read(await p.JobAsync(jobId)).RequestedBy);
        Assert.Equal((ScanUploadException.Conflict, "This scan is being processed."), (again.StatusCode, again.Message));
    }

    [Fact]
    public async Task AQueuedJobNobodyTook_FailsTheScan_WhichMayThenStartAgain()
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h);
        var scanId = await p.ReceivePhotoScanAsync();
        await p.Service.StartAsync(h.WallId, scanId, null, None);

        p.Clock.Advance(TimeSpan.FromDays(15));
        await p.Queue.SweepAsync(None);

        var capture = await p.CaptureAsync(scanId);
        Assert.Equal(WallCaptureStatus.ProcessingFailed, capture.Status);
        Assert.Equal("Processing failed: no 3D runner processed the scan within 14 days. Retry processes the scan again", capture.Stage);
        Assert.NotEqual(Guid.Empty, await p.Service.StartAsync(h.WallId, scanId, null, None));
    }
}
