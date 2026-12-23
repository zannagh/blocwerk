// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text;
using System.Text.Json.Nodes;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>
/// A wall's first model from a runner-made create result, through the companion app's routes: the result as the runner
/// writes it (<c>result.json</c> with the contract's <c>placement</c> block for a reference scan, <c>place/model.json</c> as an
/// exported row), proposed, read, confirmed, and the scan imported as the update of the new model.
/// </summary>
public sealed class ScanCreateEndToEndTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), "bwk-scan-create-e2e", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task ARunnerMadeCreateResult_IsProposed_ReadAndConfirmedThroughTheAppRoutes_ThenImported()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h, start: false);
        await ScanCreateProposalTests.SetModelActiveAsync(h, s.Wall.ModelId, false);
        await s.Service.StartAsync(s.Wall.WallId, s.ScanId, null, default);
        var zip = ScanResultZip.Pipeline(new ScanJobFiles(s.Files).Read(await s.JobAsync()));
        zip.Files[ScanResultChecks.CreatedModelFile] = Encoding.UTF8.GetBytes(new JsonObject { ["Json"] = ScanCreatedModelSample.Json }.ToJsonString());
        zip.Result = r =>
        {
            r["placement"] = new JsonObject { ["method"] = "scan", ["grade"] = "reference" };
            return r;
        };
        var uploaded = await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, File.OpenRead(zip.Write(Path.Combine(dir, "result.zip"))), default);

        var app = Controller(s);
        var proposal = Assert.IsType<ScanModelProposal>(Assert.IsType<OkObjectResult>(await app.Get(s.Wall.WallId, s.ScanId, default)).Value);
        var confirmed = Assert.IsType<OkObjectResult>(await app.Confirm(s.Wall.WallId, s.ScanId, new ScanModelConfirmation(30, []), default));
        var after = Assert.IsType<ObjectResult>(await app.Get(s.Wall.WallId, s.ScanId, default));
        var elsewhere = await app.Discard(Guid.NewGuid(), s.ScanId, null, default);

        Assert.Equal(WallCaptureStatus.ModelProposed, uploaded.Status);
        Assert.Equal((2, 1, 5), (proposal.Facets.Count, proposal.Unsure.Count, proposal.Edges.Count));
        Assert.Equal(WallCaptureStatus.Imported, Assert.IsType<ScanImportOutcome>(confirmed.Value).Status);
        Assert.Equal(StatusCodes.Status409Conflict, after.StatusCode);
        Assert.IsType<NotFoundResult>(elsewhere);
        Assert.Equal(WallCaptureStatus.Imported, (await s.CaptureAsync()).Status);
    }

    private static DeviceScanProposalController Controller(ScanImportScenario s) =>
        new(s.Harness.DbContextFactory, s.Harness.CurrentUser, s.Service)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() },
            },
        };
}
