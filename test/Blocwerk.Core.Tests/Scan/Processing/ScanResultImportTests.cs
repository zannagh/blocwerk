// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>A result uploaded by hand: checked like a runner's, imported as the admin who started the job, failures kept for a retry.</summary>
public class ScanResultImportTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task AGoodResult_OpensTheUpdate_AsTheAdminWhoStartedIt_AndASecondImportChangesNothing()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);

        var outcome = await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, s.ResultZip(), None);

        Assert.Equal((WallCaptureStatus.Imported, ScanResultImporter.ImportedStage), (outcome.Status, outcome.Stage));
        Assert.NotNull(outcome.RefreshId);
        Assert.Equal([h.Owner.Id], s.Actors.Users);
        var job = await s.JobAsync();
        Assert.Equal((GpuJobStatus.Succeeded, true), (job.Status, job.InstalledAt is not null));
        await using (var db = h.CreateContext())
        {
            Assert.NotNull(await WallUpdateSessions.FindOpenAsync(db, s.Wall.WallId));
        }

        var again = await s.Importer.ImportAsync(s.JobId, None);
        Assert.Equal((WallCaptureStatus.Imported, (Guid?)null), (again.Status, again.RefreshId));
        Assert.Single(s.Actors.Users);
        var upload = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, s.ResultZip(), None));
        Assert.Equal(ScanUploadException.Conflict, upload.StatusCode);
    }

    [Fact]
    public async Task ARefusedResult_Answers422_AndLeavesTheJobAndScanAsTheyWere()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        var zipsBefore = Directory.GetFiles(Path.GetDirectoryName(s.Files.ResolvePhysicalPath("probe.bin")!)!, "*.zip").Length;

        var refused = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.UploadResultAsync(
            s.Wall.WallId, s.ScanId, s.ResultZip(z => z.Files.Remove("photos/IMG_A.jpg")), None));

        Assert.Equal(ScanUploadException.Unprocessable, refused.StatusCode);
        Assert.Equal("The result was refused: The result has no photos/IMG_A.jpg for the job's photo photos/IMG_A.heic.", refused.Message);
        Assert.Equal((GpuJobStatus.Queued, WallCaptureStatus.ProcessingQueued), ((await s.JobAsync()).Status, (await s.CaptureAsync()).Status));
        Assert.Equal(zipsBefore, Directory.GetFiles(Path.GetDirectoryName(s.Files.ResolvePhysicalPath("probe.bin")!)!, "*.zip").Length);
    }

    [Fact]
    public async Task AnotherOpenUpdate_FailsTheScan_KeepsTheResult_AndRetryImportsItWithoutANewJob()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        await using (var db = h.CreateContext())
        {
            db.WallRefreshes.Add(new WallRefresh { WallId = s.Wall.WallId, CreatedByUserId = h.Owner.Id, Status = WallRefreshStatus.ReadyToApply });
            await db.SaveChangesAsync();
        }

        var failed = await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, s.ResultZip(), None);
        Assert.Equal(WallCaptureStatus.ProcessingFailed, failed.Status);
        Assert.Equal("Processing failed: Another update of this wall is open. Finish or discard it first." + ScanResultImporter.KeptHint, failed.Stage);
        Assert.NotNull((await s.JobAsync()).ResultPath);
        await using (var db = h.CreateContext())
        {
            await db.WallRefreshes.IgnoreQueryFilters().ExecuteDeleteAsync();
        }

        var retried = await s.Service.StartAsync(s.Wall.WallId, s.ScanId, null, None);

        Assert.Equal(s.JobId, retried);
        Assert.Equal(WallCaptureStatus.Imported, (await s.CaptureAsync()).Status);
    }

    [Fact]
    public async Task AChangedModel_FailsTheImport_AndRetryQueuesANewJob()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.WallGeometryModels.IgnoreQueryFilters().Where(m => m.WallId == s.Wall.WallId).ExecuteUpdateAsync(x => x.SetProperty(m => m.Json, ScanImportScenario.ModelWithFacet + " "));
        }

        var failed = await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, s.ResultZip(), None);
        var retried = await s.Service.StartAsync(s.Wall.WallId, s.ScanId, null, None);

        Assert.StartsWith("Processing failed: The wall's 3D model changed since processing started; process the scan again.", failed.Stage);
        Assert.NotEqual(s.JobId, retried);
        Assert.Equal(WallCaptureStatus.ProcessingQueued, (await s.CaptureAsync()).Status);
    }

    [Fact]
    public async Task WhileARunnerHoldsTheJob_OrForAModerator_AnUploadIsRefused()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        var moderator = new User { Identifier = "scan-moderator", DisplayName = "Moderator" };
        await using (var db = h.CreateContext())
        {
            await db.GpuJobs.IgnoreQueryFilters().Where(j => j.Id == s.JobId).ExecuteUpdateAsync(x => x.SetProperty(j => j.Status, GpuJobStatus.Running));
            db.Users.Add(moderator);
            db.WallMembers.Add(new WallMember { WallId = s.Wall.WallId, UserId = moderator.Id, Role = WallRole.Moderator });
            await db.SaveChangesAsync();
        }

        var running = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, s.ResultZip(), None));
        h.ActingUser = moderator;

        Assert.Equal("A 3D runner is processing this scan right now; wait for its result.", running.Message);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, s.ResultZip(), None));
    }
}
