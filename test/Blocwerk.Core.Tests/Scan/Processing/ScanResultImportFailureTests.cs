// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>An import never leaves a scan Importing, and a retry acts as the admin who presses it.</summary>
public class ScanResultImportFailureTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task AnUnexpectedErrorInTheImport_FailsTheScanWithItsReason_AndKeepsTheResult()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);

        // Listed with its hash, so the check passes; the importer trips over it.
        var outcome = await s.Service.UploadResultAsync(
            s.Wall.WallId, s.ScanId, s.ResultZip(z => z.Files["photos/photos.json"] = Encoding.UTF8.GetBytes("{ not json")), None);

        Assert.Equal(WallCaptureStatus.ProcessingFailed, outcome.Status);
        Assert.Equal("Processing failed: the import stopped unexpectedly. The result is kept: Retry imports it again.", outcome.Stage);
        Assert.NotNull((await s.JobAsync()).ResultPath);
        Assert.Equal(WallCaptureStatus.ProcessingFailed, (await s.CaptureAsync()).Status);
    }

    [Fact]
    public async Task AScanLeftImporting_IsFailedByTheSweep_WhichAlsoRunsAtStartup()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.WallCaptures.IgnoreQueryFilters().Where(c => c.Id == s.ScanId)
                .ExecuteUpdateAsync(x => x.SetProperty(c => c.Status, WallCaptureStatus.Importing));
        }

        await s.Queue.SweepAsync(None);

        var capture = await s.CaptureAsync();
        Assert.Equal(WallCaptureStatus.ProcessingFailed, capture.Status);
        Assert.Equal("Processing failed: the import was interrupted. The result is kept: Retry imports it again.", capture.Stage);
    }

    [Fact]
    public async Task ARetry_ActsAsTheAdminWhoPressesIt_AndRecordsThem()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        var other = new User { Identifier = "second-admin", DisplayName = "Second admin" };
        await using (var db = h.CreateContext())
        {
            db.Users.Add(other);
            db.WallMembers.Add(new WallMember { WallId = s.Wall.WallId, UserId = other.Id, Role = WallRole.Admin });
            db.WallRefreshes.Add(new WallRefresh { WallId = s.Wall.WallId, CreatedByUserId = h.Owner.Id, Status = WallRefreshStatus.ReadyToApply });
            await db.SaveChangesAsync();
        }

        Assert.Equal(WallCaptureStatus.ProcessingFailed, (await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, s.ResultZip(), None)).Status);
        await using (var db = h.CreateContext())
        {
            await db.WallRefreshes.IgnoreQueryFilters().ExecuteDeleteAsync();
        }

        h.ActingUser = other;
        Assert.Equal(s.JobId, await s.Service.StartAsync(s.Wall.WallId, s.ScanId, null, None));

        Assert.Equal(WallCaptureStatus.Imported, (await s.CaptureAsync()).Status);
        Assert.Equal(other.Id, s.Actors.Users[^1]);
        Assert.Equal(other.Id, new ScanJobFiles(s.Files).Read(await s.JobAsync()).RequestedBy);
    }
}
