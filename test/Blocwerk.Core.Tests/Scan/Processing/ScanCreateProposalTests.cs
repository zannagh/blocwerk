// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Geometry;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>
/// A create job's result on a wall without a model is stored as the wall's proposed model and waits; confirming it (angle,
/// unsure pieces) activates it and imports the scan as the update of that model; discarding it leaves the wall as it was.
/// </summary>
public sealed class ScanCreateProposalTests : IDisposable
{
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly string dir = Path.Combine(Path.GetTempPath(), "bwk-scan-proposal", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task ACreateResult_OnAWallWithoutAModel_IsProposed_AndNothingIsImportedYet()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h, start: false);
        var (jobId, outcome) = await UploadCreateResultAsync(s);

        var model = await ProposedModelAsync(h, jobId);
        var job = await s.JobAsync();
        Assert.Equal((WallCaptureStatus.ModelProposed, ScanResultImporter.ProposedStage, (Guid?)null), (outcome.Status, outcome.Stage, outcome.RefreshId));
        Assert.Equal((false, WallGeometryFrameSource.Features, 3000.0, 2651.6), (model.IsActive, model.FrameSource, model.WidthMm, model.HeightMm));
        Assert.Null(await ActiveModelAsync(h, s.Wall.WallId));
        Assert.Equal((true, (DateTimeOffset?)null), (job.ResultPath is not null, job.InstalledAt));
    }

    [Fact]
    public async Task APendingProposal_CannotBeActivatedFromTheModelHistory()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h, start: false);
        var (jobId, _) = await UploadCreateResultAsync(s);
        var proposed = await ProposedModelAsync(h, jobId);

        await Assert.ThrowsAsync<UserFacingException>(() => WallGlyphSettingsTests.Service(h).ActivateGeometryAsync(proposed.Id));

        Assert.Null(await ActiveModelAsync(h, s.Wall.WallId));
    }

    [Fact]
    public async Task AProposalAnEarlierJobOfTheScanLeftBehind_IsReplacedByTheNewOne()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h, start: false);
        var (jobId, _) = await UploadCreateResultAsync(s, beforeUpload: async () =>
        {
            await using var db = h.CreateContext();
            var job = await db.GpuJobs.IgnoreQueryFilters().AsNoTracking().SingleAsync(j => j.CaptureId == s.ScanId);
            var earlier = Guid.NewGuid();
            job.Id = earlier;
            job.Status = GpuJobStatus.Failed;
            db.GpuJobs.Add(job);
            db.WallGeometryModels.Add(new WallGeometryModel
            {
                WallId = s.Wall.WallId, Json = ScanCreatedModelSample.With(_ => { }), SchemaVersion = 1, Source = ScanResultImporter.ProposalSource(earlier),
                CreatedByUserId = h.Owner.Id, IsActive = false, FrameSource = WallGeometryFrameSource.Features,
            });
            await db.SaveChangesAsync();
        });

        await using var check = h.CreateContext();
        var sources = await check.WallGeometryModels.IgnoreQueryFilters()
            .Where(m => m.WallId == s.Wall.WallId && !m.IsActive && m.Source.StartsWith("scan job ")).Select(m => m.Source).ToListAsync();
        Assert.Equal([ScanResultImporter.ProposalSource(jobId)], sources);
    }

    [Fact]
    public async Task TheProposal_ShowsTheSurfaces_TheUnsurePiece_TheEdgesWithTheirKinds_AndTheWarnings()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h, start: false);
        var (jobId, _) = await UploadCreateResultAsync(s);

        var proposal = await s.Service.GetProposalAsync(s.Wall.WallId, s.ScanId, None);

        Assert.Equal((jobId, 3000.0, 2651.6, 30), (proposal.JobId, proposal.WidthMm, proposal.HeightMm, proposal.AngleDeg));
        Assert.Equal(["Main surface", "Kickboard"], proposal.Facets.Select(f => f.Name));
        Assert.Equal(new[] { 3000.0, 2251.6 }, proposal.Facets[0].FrontMm[2]);
        Assert.Equal(("u0", "not joined to the wall", 2.0), (proposal.Unsure[0].Id, proposal.Unsure[0].Reason, proposal.Unsure[0].AreaM2));
        Assert.Equal(["fold", "coverageEnd", "plainSurface", "depthJump", "plainSurface"], proposal.Edges.Select(e => e.Kind));
        Assert.Equal([true, false, true, true, true], proposal.Edges.Select(e => e.Sure));
        Assert.Equal(new[] { 3000.0, 2251.6 }, proposal.Edges[1].ToMm);
        Assert.Equal(2, proposal.Warnings.Count);
    }

    [Fact]
    public async Task Confirming_WithAnAngleAndAKeptPiece_ActivatesTheModel_WritesTheSegments_AndImportsTheScan()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h, start: false);
        var (jobId, _) = await UploadCreateResultAsync(s);

        var outcome = await s.Service.ConfirmProposalAsync(s.Wall.WallId, s.ScanId, new ScanModelConfirmation(35, ["u0"]), None);

        await using var db = h.CreateContext();
        var active = await ActiveModelAsync(h, s.Wall.WallId);
        var document = WallGeometryDocument.Parse(active!.Json);
        var segments = await db.WallSegments.Where(x => x.WallId == s.Wall.WallId).OrderBy(x => x.SortOrder).ToListAsync();
        Assert.Equal((WallCaptureStatus.Imported, true), (outcome.Status, outcome.RefreshId is not null));
        Assert.Equal(ScanResultImporter.ProposalSource(jobId), active.Source);
        Assert.Equal((35.0, 3), (document.Segments[0].DeclaredAngleDeg, document.Segments.Count));
        Assert.Equal(35, (await db.Walls.FirstAsync(w => w.Id == s.Wall.WallId)).Angle);
        Assert.Equal(["Main surface", "Kickboard", "Surface 2"], segments.Select(x => x.Name));
        Assert.Equal([35, 0, 0], segments.Select(x => x.Angle));
        Assert.Equal([0, 0, -60], segments.Select(x => x.Yaw));
        Assert.Equal([30.2, 0.4, 0.0], segments.Select(x => x.MeasuredAngle ?? -1));
        Assert.NotNull((await s.JobAsync()).InstalledAt);
    }

    [Fact]
    public async Task Confirming_WithoutEdits_KeepsTheMeasuredAngle_AndDropsTheUnsurePiece()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h, start: false);
        await UploadCreateResultAsync(s);

        await s.Service.ConfirmProposalAsync(s.Wall.WallId, s.ScanId, new ScanModelConfirmation(null, null), None);

        await using var db = h.CreateContext();
        var document = WallGeometryDocument.Parse((await ActiveModelAsync(h, s.Wall.WallId))!.Json);
        Assert.Equal((2, (double?)null), (document.Segments.Count, document.Segments[0].DeclaredAngleDeg));
        Assert.Equal(30, (await db.Walls.FirstAsync(w => w.Id == s.Wall.WallId)).Angle);
        Assert.Equal(2, await db.WallSegments.CountAsync(x => x.WallId == s.Wall.WallId));
    }

    [Fact]
    public async Task Discarding_DeletesTheProposal_AndRetryProposesTheKeptResultAgain()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h, start: false);
        var (jobId, _) = await UploadCreateResultAsync(s);

        await s.Service.DiscardProposalAsync(s.Wall.WallId, s.ScanId, null, None);
        var discarded = await s.CaptureAsync();
        var gone = await ProposalCountAsync(h, jobId);
        await s.Service.StartAsync(s.Wall.WallId, s.ScanId, null, None);

        Assert.Equal((WallCaptureStatus.ProcessingFailed, WallScanProcessService.DiscardedStage, 0), (discarded.Status, discarded.Stage, gone));
        Assert.Equal((WallCaptureStatus.ModelProposed, 1), ((await s.CaptureAsync()).Status, await ProposalCountAsync(h, jobId)));
        Assert.Null(await ActiveModelAsync(h, s.Wall.WallId));
    }

    [Theory]
    [InlineData("markers", "lists markers")]
    [InlineData("marker-frame", "is not framed by the scan")]
    [InlineData("edge-kind", "has an unknown kind")]
    [InlineData("edge-facet", "names the facet \"9\"")]
    [InlineData("unsure-id", "has the id of another facet")]
    [InlineData("no-facets", "is not usable")]
    [InlineData("unsure-facet-text", "has no facet with a usable id")]
    [InlineData("unsure-facet-number", "has no facet with a usable id")]
    [InlineData("quality-text", "is not usable")]
    [InlineData("checks-number", "is not usable")]
    [InlineData("scan-text", "quality.scan is not an object")]
    public async Task ABadModelUploadedByHand_Answers422WithTheReason_AndLeavesTheScanAsItWas(string spoil, string reason)
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h, start: false);
        var (jobId, path) = await CreateResultAsync(s, zip => Spoil(zip, spoil));

        var refused = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, File.OpenRead(path), None));

        Assert.Equal(ScanUploadException.Unprocessable, refused.StatusCode);
        Assert.StartsWith("The result was refused: ", refused.Message, StringComparison.Ordinal);
        Assert.Contains(reason, refused.Message, StringComparison.Ordinal);
        var (job, scan) = (await s.JobAsync(), await s.CaptureAsync());
        Assert.Equal((GpuJobStatus.Queued, null, null), (job.Status, job.ResultPath, job.Error));
        Assert.Equal((WallCaptureStatus.ProcessingQueued, null), (scan.Status, scan.Error));
        Assert.Equal(0, await ProposalCountAsync(h, jobId));
    }

    [Fact]
    public async Task ARunnersResultWithABadModel_IsDropped_AndTheScanSaysSoInOurWords()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h, start: false);
        var (jobId, path) = await CreateResultAsync(s, zip => Spoil(zip, "edge-kind"));

        // As a runner's delivery reaches the import: stored on the job, without the check of an upload by hand.
        await using (var zip = File.OpenRead(path))
        {
            Assert.True(await s.Queue.TakeScanResultAsync(jobId, await s.Files.SaveStreamAsync(zip, ".zip", zip.Length, None), zip.Length, None));
        }

        var outcome = await s.Importer.ImportAsync(jobId, None);

        Assert.Equal(
            (WallCaptureStatus.ProcessingFailed, "Processing failed: the scan's result did not pass the checks. Retry processes the scan again"),
            (outcome.Status, outcome.Stage));
        Assert.Contains(s.Log.Lines, l => l.Message.Contains("has an unknown kind", StringComparison.Ordinal));
        var job = await s.JobAsync();
        Assert.Equal((null, ScanResultImporter.RefusedReason, ScanResultImporter.RefusedReason), (job.ResultPath, job.Error, (await s.CaptureAsync()).Error));
        Assert.Equal(0, await ProposalCountAsync(h, jobId));
    }

    [Fact]
    public async Task AWallThatGotAModelMeanwhile_RefusesTheResult_AndKeepsIt()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h, start: false);

        var (_, outcome) = await UploadCreateResultAsync(s, beforeUpload: () => SetModelActiveAsync(h, s.Wall.ModelId, true));

        Assert.Equal(WallCaptureStatus.ProcessingFailed, outcome.Status);
        Assert.Contains(ScanResultImporter.GotAModelRefusal + ScanResultImporter.KeptHint, outcome.Stage);
        Assert.NotNull((await s.JobAsync()).ResultPath);
    }

    [Fact]
    public async Task AWallThatGotAModelWhileItsProposalWaited_RefusesTheConfirmation()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h, start: false);
        await UploadCreateResultAsync(s);
        await SetModelActiveAsync(h, s.Wall.ModelId, true);

        var refused = await Assert.ThrowsAsync<UserFacingException>(
            () => s.Service.ConfirmProposalAsync(s.Wall.WallId, s.ScanId, new ScanModelConfirmation(null, null), None));

        Assert.Equal(ScanResultImporter.GotAModelRefusal, refused.Message);
        Assert.Equal(WallCaptureStatus.ModelProposed, (await s.CaptureAsync()).Status);
        Assert.Equal(s.Wall.ModelId, (await ActiveModelAsync(h, s.Wall.WallId))!.Id);
    }

    [Fact]
    public async Task AnotherScansProposalWaiting_KeepsTheResultForLater()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h, start: false);

        var (_, outcome) = await UploadCreateResultAsync(s, beforeUpload: async () =>
        {
            await using var db = h.CreateContext();
            db.WallCaptures.Add(new WallCapture
            {
                WallId = s.Wall.WallId, CreatedByUserId = h.Owner.Id, Status = WallCaptureStatus.ModelProposed, GeometryMode = WallCaptureGeometryMode.Device,
            });
            await db.SaveChangesAsync();
        });

        Assert.Equal(WallCaptureStatus.ProcessingFailed, outcome.Status);
        Assert.Contains(WallScanProcessService.ProposalWaitsRefusal, outcome.Stage);
        Assert.NotNull((await s.JobAsync()).ResultPath);
    }

    [Theory]
    [InlineData(95, null, "angleDeg must be from 0 to 90.")]
    [InlineData(null, "u7", "\"u7\" is not one of the proposal's unsure pieces.")]
    public async Task AConfirmationBeyondTheAllowedEdits_Is400(int? angle, string? keep, string reason)
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h, start: false);
        await UploadCreateResultAsync(s);

        var refused = await Assert.ThrowsAsync<Capture.Scan.ScanUploadException>(() => s.Service.ConfirmProposalAsync(
            s.Wall.WallId, s.ScanId, new ScanModelConfirmation(angle, keep is null ? null : [keep]), None));

        Assert.Equal((400, reason), (refused.StatusCode, refused.Message));
        Assert.Null(await ActiveModelAsync(h, s.Wall.WallId));
    }

    [Fact]
    public async Task AResultWhoseModelHashIsNotItsListedModel_IsRefusedOnUpload()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h, start: false);

        var refused = await Assert.ThrowsAsync<Capture.Scan.ScanUploadException>(() => UploadCreateResultAsync(
            s, zip => zip.Result = r =>
            {
                r["model"]!["sha256"] = new string('a', 64);
                return r;
            }));

        Assert.Contains("model.sha256 is not the SHA-256 of place/model.json", refused.Message);
        Assert.Equal(WallCaptureStatus.ProcessingQueued, (await s.CaptureAsync()).Status);
    }

    internal static async Task SetModelActiveAsync(WallTestHarness h, Guid modelId, bool active)
    {
        await using var db = h.CreateContext();
        await db.WallGeometryModels.IgnoreQueryFilters().Where(m => m.Id == modelId).ExecuteUpdateAsync(x => x.SetProperty(m => m.IsActive, active));
    }

    private static void Spoil(ScanResultZip zip, string spoil)
    {
        zip.Files[ScanResultChecks.CreatedModelFile] = System.Text.Encoding.UTF8.GetBytes(ScanCreatedModelSample.With(root =>
        {
            var scan = root["quality"]!["scan"]!;
            switch (spoil)
            {
                case "markers": root["markers"] = System.Text.Json.Nodes.JsonNode.Parse("""[{"id": 1, "facet": "0", "cornersPlaneMm": [[0,0],[80,0],[80,80],[0,80]]}]"""); break;
                case "marker-frame":
                    root["world"]!["frameSource"] = "markers";
                    root["markers"] = System.Text.Json.Nodes.JsonNode.Parse("""[{"id": 1, "facet": "0", "cornersPlaneMm": [[0,0],[80,0],[80,80],[0,80]]}]""");
                    break;
                case "edge-kind": scan["edges"]![0]!["kind"] = "cliff"; break;
                case "edge-facet": scan["edges"]![0]!["facet"] = "9"; break;
                case "unsure-id": scan["unsure"]![0]!["facet"]!["id"] = "0"; break;
                case "unsure-facet-text": scan["unsure"]![0]!["facet"] = "7"; break;
                case "unsure-facet-number": scan["unsure"]![0]!["facet"] = 7; break;
                case "quality-text": root["quality"] = "good"; break;
                case "checks-number": root["quality"]!["checks"] = 1; break;
                case "scan-text": root["quality"]!["scan"] = "good"; break;
                default: root["segments"] = new System.Text.Json.Nodes.JsonArray(); break;
            }
        }));
    }

    /// <summary>Takes the wall's model away, starts the scan (a create job) and uploads its result; answers the job and the outcome.</summary>
    private async Task<(Guid JobId, ScanImportOutcome Outcome)> UploadCreateResultAsync(
        ScanImportScenario s, Action<ScanResultZip>? spoil = null, Func<Task>? beforeUpload = null)
    {
        var (jobId, path) = await CreateResultAsync(s, spoil);
        if (beforeUpload is not null)
        {
            await beforeUpload();
        }

        return (jobId, await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, File.OpenRead(path), None));
    }

    /// <summary>Takes the wall's model away, starts the scan (a create job) and writes its result; answers the job and the zip.</summary>
    private async Task<(Guid JobId, string Path)> CreateResultAsync(ScanImportScenario s, Action<ScanResultZip>? spoil)
    {
        await SetModelActiveAsync(s.Harness, s.Wall.ModelId, false);
        var jobId = await s.Service.StartAsync(s.Wall.WallId, s.ScanId, null, None);
        var zip = ScanResultZip.Pipeline(new ScanJobFiles(s.Files).Read(await s.JobAsync()));
        spoil?.Invoke(zip);
        return (jobId, zip.Write(Path.Combine(dir, $"{Guid.NewGuid():N}.zip")));
    }

    private static async Task<WallGeometryModel> ProposedModelAsync(WallTestHarness h, Guid jobId)
    {
        await using var db = h.CreateContext();
        return await db.WallGeometryModels.IgnoreQueryFilters().SingleAsync(m => m.Source == ScanResultImporter.ProposalSource(jobId));
    }

    private static async Task<int> ProposalCountAsync(WallTestHarness h, Guid jobId)
    {
        await using var db = h.CreateContext();
        return await db.WallGeometryModels.IgnoreQueryFilters().CountAsync(m => m.Source == ScanResultImporter.ProposalSource(jobId));
    }

    private static async Task<WallGeometryModel?> ActiveModelAsync(WallTestHarness h, Guid wallId)
    {
        await using var db = h.CreateContext();
        return await db.WallGeometryModels.IgnoreQueryFilters().FirstOrDefaultAsync(m => m.WallId == wallId && m.IsActive);
    }
}
