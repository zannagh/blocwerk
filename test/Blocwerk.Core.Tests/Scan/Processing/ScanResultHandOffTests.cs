// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>With the background worker's handoff, an upload answers before the import, which then runs from the handoff.</summary>
public class ScanResultHandOffTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task AnUpload_AnswersImportingAtOnce_SurvivesTheSweep_AndTheOfferedJobImports()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        var handoff = new ScanResultHandoff();

        var answer = await WithHandOff(s, handoff).UploadResultAsync(s.Wall.WallId, s.ScanId, s.ResultZip(), None);

        Assert.Equal((WallCaptureStatus.Importing, (Guid?)null), (answer.Status, answer.RefreshId));
        Assert.Empty(s.Actors.Users);
        await SweepAsync(s);
        Assert.Equal(WallCaptureStatus.Importing, (await s.CaptureAsync()).Status);

        var outcome = await s.Importer.ImportAsync(await OfferedAsync(handoff), None);

        Assert.Equal(WallCaptureStatus.Imported, outcome.Status);
        Assert.NotNull(outcome.RefreshId);
        Assert.Equal([h.Owner.Id], s.Actors.Users);
        Assert.False(ScanImportsWaiting.Has(s.ScanId));
    }

    [Fact]
    public async Task AnOfferLostInARestart_FailsTheScanWithItsResultKept()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        await WithHandOff(s, new ScanResultHandoff()).UploadResultAsync(s.Wall.WallId, s.ScanId, s.ResultZip(), None);

        ScanImportsWaiting.Remove(s.ScanId); // what a restart forgets
        await SweepAsync(s);

        Assert.Equal(WallCaptureStatus.ProcessingFailed, (await s.CaptureAsync()).Status);
        Assert.NotNull((await s.JobAsync()).ResultPath);
    }

    [Fact]
    public async Task TheUploadRoute_Answers202WhileTheImportWaits()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        await using var zip = s.ResultZip();
        var http = new DefaultHttpContext();
        http.Request.ContentType = "application/zip";
        http.Request.Body = zip;

        var result = await WallScanProcessEndpoints.ResultAsync(s.Wall.WallId, s.ScanId, http, WithHandOff(s, new ScanResultHandoff()), None);

        Assert.Equal(StatusCodes.Status202Accepted, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
        ScanImportsWaiting.Remove(s.ScanId);
    }

    private static WallScanProcessService WithHandOff(ScanImportScenario s, ScanResultHandoff handoff) => new(
        s.Harness.DbContextFactory, s.Harness.CurrentUser, s.Files, s.Queue, NullLogger<WallScanProcessService>.Instance,
        resultImporter: s.Importer, resultHandoff: handoff);

    private static async Task SweepAsync(ScanImportScenario s)
    {
        await using var db = s.Harness.CreateContext();
        await s.Queue.ResetStuckScanImportsAsync(db, None);
    }

    private static async Task<Guid> OfferedAsync(ScanResultHandoff handoff)
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await foreach (var jobId in handoff.ReadAllAsync(cancel.Token))
        {
            return jobId;
        }

        throw new InvalidOperationException("Nothing was offered.");
    }
}
