// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>
/// The placement report of an imported result is kept with its scan and listed with it (the web list and the app's
/// <c>scan-mode</c> route read the same list); a result without one (an older runner) imports as before.
/// </summary>
public sealed class ScanPlacementImportTests : IDisposable
{
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly string dir = Path.Combine(Path.GetTempPath(), "bwk-scan-placement", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task AResultWithAReport_ImportsTheUpdate_AndTheScanListShowsTheReport()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);

        var outcome = await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, s.ResultZip(z => z.Result = WithPlacement(ScanPlacementReportTests.ContractExample)), None);

        Assert.Equal(WallCaptureStatus.Imported, outcome.Status);
        var listed = Assert.Single(await List(h, s).ListAsync(s.Wall.WallId, None)).Placement!;
        Assert.Equal(("holds", 11.7, "good", 0.99516), (listed.Method, listed.AccuracyMm, listed.Grade, listed.SizeVsModel!.Scale));
        Assert.Equal(["size-unpinned"], listed.Warnings);
        Assert.Equal(["film-wall-ends"], listed.Tips);

        // The app reads the list as JSON: the report in the contract's own shape.
        var json = JsonNode.Parse(JsonSerializer.Serialize(listed, new JsonSerializerOptions(JsonSerializerDefaults.Web)))!;
        Assert.Equal("good", (string?)json["grade"]);
        Assert.Equal(5004, (double)json["sizeVsModel"]!["widthMm"]![1]!);
        Assert.Null(json["sizeVsModel"]!["scalePercent"]);
    }

    [Fact]
    public async Task AResultWithoutAReport_ImportsAsBefore_AndClearsAnEarlierReport()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        await using (var db = h.CreateContext())
        {
            (await db.WallScans.SingleAsync(w => w.CaptureId == s.ScanId)).PlacementJson = """{ "method": "holds", "grade": "poor" }""";
            await db.SaveChangesAsync();
        }

        var outcome = await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, s.ResultZip(), None);

        Assert.Equal(WallCaptureStatus.Imported, outcome.Status);
        Assert.NotNull(outcome.RefreshId);
        Assert.Null(Assert.Single(await List(h, s).ListAsync(s.Wall.WallId, None)).Placement);
    }

    [Fact]
    public async Task AReportWithoutASize_IsKeptWithoutOne()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);

        await s.Service.UploadResultAsync(
            s.Wall.WallId, s.ScanId, s.ResultZip(z => z.Result = WithPlacement("""{ "method": "holds", "grade": "poor", "accuracyMm": 24.5, "warnings": ["few-holds-found"] }""")), None);

        var listed = Assert.Single(await List(h, s).ListAsync(s.Wall.WallId, None)).Placement!;
        Assert.Equal(("poor", 24.5, (ScanSizeVsModel?)null), (listed.Grade, listed.AccuracyMm, listed.SizeVsModel));
    }

    [Theory]
    [InlineData("""{ "method": "holds" }""", "result.json's placement.grade is not one of good, fair, poor, reference.")]
    [InlineData("""{ "method": "scan", "grade": "reference" }""", "result.json's placement.method is 'scan', but this job updates the wall's existing model.")]
    public async Task AnUpdateWithAMalformedReport_IsRefused_AndNothingIsKept(string placement, string reason)
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);

        var refused = await Assert.ThrowsAsync<ScanUploadException>(() =>
            s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, s.ResultZip(z => z.Result = WithPlacement(placement)), None));

        Assert.Equal((ScanUploadException.Unprocessable, $"The result was refused: {reason}"), (refused.StatusCode, refused.Message));
        Assert.Equal(WallCaptureStatus.ProcessingQueued, (await s.CaptureAsync()).Status);
        Assert.Null(Assert.Single(await List(h, s).ListAsync(s.Wall.WallId, None)).Placement);
    }

    [Theory]
    [InlineData("scan", null)]
    [InlineData("holds", "result.json's placement.method must be 'scan' for a job that makes the wall's first model.")]
    public async Task ACreateJobsReport_SaysItWasMadeFromTheScan(string method, string? reason)
    {
        var job = ScanJobDocument.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), [new ScanJobPhoto("photos/p01.heic", "p01", 0, 0)], Guid.NewGuid(), DateTimeOffset.UtcNow);
        var zip = ScanResultZip.Pipeline(job);
        zip.Unlisted[ScanJobDocument.FileName] = Encoding.UTF8.GetBytes(job.ToJson());
        zip.Result = WithPlacement($$"""{ "method": "{{method}}", "grade": "reference" }""");
        var path = zip.Write(Path.Combine(dir, "result.zip"));

        if (reason is null)
        {
            var result = await ScanResultUnpacker.UnpackAsync(path, Path.Combine(dir, "out"), job, None);
            Assert.Equal(("scan", "reference"), (result.Placement!.Method, result.Placement.Grade));
            return;
        }

        var refused = await Assert.ThrowsAsync<InvalidDataException>(() => ScanResultUnpacker.UnpackAsync(path, Path.Combine(dir, "out"), job, None));
        Assert.Equal(reason, refused.Message);
    }

    private static Func<JsonObject, JsonObject> WithPlacement(string placement) => r =>
    {
        r["placement"] = JsonNode.Parse(placement);
        return r;
    };

    private static WallScanService List(WallTestHarness h, ScanImportScenario s) =>
        new(h.DbContextFactory, h.CurrentUser, s.Files, NullLogger<WallScanService>.Instance);
}
