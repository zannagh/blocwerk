// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>
/// A create job's result on a wall without a model is checked and stored as the wall's proposed model, and the scan waits;
/// nothing is imported yet. A bad model refuses the result.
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

    [Theory]
    [InlineData("markers", "lists markers")]
    [InlineData("marker-frame", "is not framed by the scan")]
    [InlineData("edge-kind", "has an unknown kind")]
    [InlineData("edge-facet", "names the facet \"9\"")]
    [InlineData("unsure-id", "has the id of another facet")]
    [InlineData("no-facets", "is not usable")]
    public async Task AResultWithABadModel_IsRefused_AndDropped(string spoil, string reason)
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h, start: false);
        var (jobId, outcome) = await UploadCreateResultAsync(s, zip => Spoil(zip, spoil));

        Assert.Equal(WallCaptureStatus.ProcessingFailed, outcome.Status);
        Assert.Contains("the result was refused", outcome.Stage);
        Assert.Contains(reason, outcome.Stage);
        Assert.Null((await s.JobAsync()).ResultPath);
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
                default: root["segments"] = new System.Text.Json.Nodes.JsonArray(); break;
            }
        }));
    }

    /// <summary>Takes the wall's model away, starts the scan (a create job) and uploads its result; answers the job and the outcome.</summary>
    private async Task<(Guid JobId, ScanImportOutcome Outcome)> UploadCreateResultAsync(
        ScanImportScenario s, Action<ScanResultZip>? spoil = null, Func<Task>? beforeUpload = null)
    {
        await SetModelActiveAsync(s.Harness, s.Wall.ModelId, false);
        var jobId = await s.Service.StartAsync(s.Wall.WallId, s.ScanId, null, None);
        var zip = ScanResultZip.Pipeline(new ScanJobFiles(s.Files).Read(await s.JobAsync()));
        spoil?.Invoke(zip);
        if (beforeUpload is not null)
        {
            await beforeUpload();
        }

        var path = zip.Write(Path.Combine(dir, $"{Guid.NewGuid():N}.zip"));
        return (jobId, await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, File.OpenRead(path), None));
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
