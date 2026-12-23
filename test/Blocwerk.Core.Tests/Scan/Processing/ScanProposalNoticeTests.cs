// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>A scan whose 3D model is proposed tells the wall's admins once; importing it again does not.</summary>
public sealed class ScanProposalNoticeTests : IDisposable
{
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly string dir = Path.Combine(Path.GetTempPath(), "bwk-scan-proposal-notice", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task AProposedModel_TellsTheWallsAdminsOnce_EvenWhenImportedAgain()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h, start: false);
        await ScanCreateProposalTests.SetModelActiveAsync(h, s.Wall.ModelId, false);
        var jobId = await s.Service.StartAsync(s.Wall.WallId, s.ScanId, null, None);
        var zip = ScanResultZip.Pipeline(new ScanJobFiles(s.Files).Read(await s.JobAsync()));
        var path = zip.Write(Path.Combine(dir, $"{Guid.NewGuid():N}.zip"));

        var outcome = await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, File.OpenRead(path), None);
        Assert.Equal(WallCaptureStatus.ModelProposed, outcome.Status);
        await s.Push.Received(1).NotifyWallModelProposedAsync(s.Wall.WallId, ScanAskKind.Choose);

        var again = await s.Importer.ImportAsync(jobId, None, h.Owner.Id);

        Assert.Equal(WallCaptureStatus.ModelProposed, again.Status);
        await s.Push.Received(1).NotifyWallModelProposedAsync(s.Wall.WallId, ScanAskKind.Choose);
    }

    [Fact]
    public async Task AProposalImportedAgainAfterAFailedImport_DoesNotTellTheAdminsTwice()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h, start: false);
        await ScanCreateProposalTests.SetModelActiveAsync(h, s.Wall.ModelId, false);
        var jobId = await s.Service.StartAsync(s.Wall.WallId, s.ScanId, null, None);
        var zip = ScanResultZip.Pipeline(new ScanJobFiles(s.Files).Read(await s.JobAsync()));
        var path = zip.Write(Path.Combine(dir, $"{Guid.NewGuid():N}.zip"));
        await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, File.OpenRead(path), None);
        await using (var db = h.CreateContext())
        {
            var scan = await db.WallCaptures.IgnoreQueryFilters().FirstAsync(c => c.Id == s.ScanId, None);
            scan.Status = WallCaptureStatus.ProcessingFailed;
            await db.SaveChangesAsync(None);
        }

        var again = await s.Importer.ImportAsync(jobId, None, h.Owner.Id);

        Assert.Equal(WallCaptureStatus.ModelProposed, again.Status);
        await s.Push.Received(1).NotifyWallModelProposedAsync(s.Wall.WallId, ScanAskKind.Choose);
    }
}
