// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>
/// A wall with nothing on it (no photo, no panel, no hold, no model) and a received scan with two photos side by side,
/// taken through the real services: process, propose, confirm, import, the update's run and Apply.
/// </summary>
internal sealed class FirstScanScenario : IDisposable
{
    public const string RightPhoto = "photos/IMG_B.heic";

    private readonly string dir = Path.Combine(Path.GetTempPath(), "bwk-first-scan", Guid.NewGuid().ToString("N"));

    private FirstScanScenario(ScanImportScenario scan)
    {
        Scan = scan;
        Runs = new WallRefreshService(
            scan.Harness.DbContextFactory, scan.Harness.CurrentUser, Substitute.For<IWallCaptureService>(), new WallRefreshQueue(), scan.Actors, scan.Files,
            NullLogger<WallRefreshService>.Instance, new WallCapturePipelineOptions(), wallLocks: Locks);
        Processor = new WallRefreshProcessor(
            scan.Harness.RootContextFactory, scan.Actors, new PanelPhotoPicker(Substitute.For<IImageAlignmentService>()), scan.Files,
            NullLogger<WallRefreshProcessor>.Instance, locks: Locks, push: scan.Push);
    }

    /// <summary>A worker whose reads, and those of its real push service (with a key, or it would read nothing), go through <paramref name="factory"/>.</summary>
    public WallRefreshProcessor WorkerOver(RootDbContextFactory factory) => new(
        factory, Scan.Actors, new PanelPhotoPicker(Substitute.For<IImageAlignmentService>()), Scan.Files, NullLogger<WallRefreshProcessor>.Instance, locks: Locks,
        push: new PushNotificationService(
            factory, new PushSendQueue(), new VapidOptions(), new Core.Services.Apns.ApnsSendQueue(), Tests.Apns.ApnsTestData.ConfiguredOptions(),
            NullLogger<PushNotificationService>.Instance));

    public ScanImportScenario Scan { get; }

    public WallRefreshService Runs { get; }

    public WallRefreshProcessor Processor { get; }

    public Guid WallId => Scan.Wall.WallId;

    private WallTestHarness Harness => Scan.Harness;

    private WallRefreshLocks Locks { get; } = new(TimeSpan.FromSeconds(5));

    public static async Task<FirstScanScenario> CreateAsync(WallTestHarness harness, IHoldOverlapMatcher? matcher = null)
    {
        var s = new FirstScanScenario(await ScanImportScenario.CreateAsync(harness, start: false, matcher));
        await s.EmptyTheWallAsync();
        await s.AddTheRightPhotoAsync();
        return s;
    }

    /// <summary>Processes the scan and delivers its result: the wall's first model waits for a person.</summary>
    public async Task ProposeAsync()
    {
        await Scan.Service.StartAsync(WallId, Scan.ScanId, null, CancellationToken.None);
        var zip = ScanResultZip.Pipeline(new ScanJobFiles(Scan.Files).Read(await Scan.JobAsync()));
        await Scan.Service.UploadResultAsync(WallId, Scan.ScanId, File.OpenRead(zip.Write(Path.Combine(dir, "result.zip"))), CancellationToken.None);
    }

    public Task<ScanImportOutcome> ConfirmAsync() =>
        Scan.Service.ConfirmProposalAsync(WallId, Scan.ScanId, new ScanModelConfirmation(30, []), CancellationToken.None);

    /// <summary>Proposes and confirms the model, which opens the update's run; the worker has not taken it up yet.</summary>
    public async Task<Guid> ImportAsync()
    {
        await ProposeAsync();
        await ConfirmAsync();
        return (await RunAsync()).Id;
    }

    /// <summary>The worker takes the run up.</summary>
    public async Task<WallRefresh> WorkAsync(Guid runId)
    {
        await Processor.ProcessAsync(runId, CancellationToken.None);
        return await RunAsync();
    }

    /// <summary>Applies the update as an admin does; the worker carries it out.</summary>
    public async Task ApplyAsync(Guid runId)
    {
        await Runs.ApplyAsync(runId);
        await Processor.ProcessAsync(runId, CancellationToken.None);
        var run = await RunAsync();
        Assert.True(run.Status == WallRefreshStatus.Done, run.Error);
    }

    public async Task<WallRefresh> RunAsync()
    {
        await using var db = Harness.CreateContext();
        return await db.WallRefreshes.AsNoTracking().OrderByDescending(r => r.CreatedAt).FirstAsync(r => r.WallId == WallId);
    }

    public async Task<Wall> WallAsync()
    {
        await using var db = Harness.CreateContext();
        return await db.Walls.AsNoTracking().FirstAsync(w => w.Id == WallId);
    }

    /// <summary>The live holds with the panel column each is on.</summary>
    public async Task<List<(Guid Id, int Col)>> LiveHoldsAsync()
    {
        await using var db = Harness.CreateContext();
        var holds = await (await LiveWallHolds.QueryAsync(db, WallId)).Select(x => new { x.Id, x.WallPanelId }).ToListAsync();
        var columns = await db.WallPanels.Where(p => p.WallId == WallId).ToDictionaryAsync(p => p.Id, p => p.Col);
        return holds.Select(x => (x.Id, columns[x.WallPanelId!.Value])).ToList();
    }

    public void Dispose()
    {
        Scan.Dispose();
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private async Task EmptyTheWallAsync()
    {
        await using var db = Harness.CreateContext();
        await db.BoulderHolds.ExecuteDeleteAsync();
        await db.Boulders.IgnoreQueryFilters().Where(b => b.WallId == WallId).ExecuteDeleteAsync();
        await db.Holds.IgnoreQueryFilters().Where(x => x.WallId == WallId).ExecuteDeleteAsync();
        await db.WallPanels.IgnoreQueryFilters().Where(p => p.WallId == WallId).ExecuteDeleteAsync();
        await db.WallGeometryModels.IgnoreQueryFilters().Where(m => m.WallId == WallId).ExecuteDeleteAsync();
        var wall = await db.Walls.FirstAsync(w => w.Id == WallId);
        (wall.Photo, wall.PhotoContentType, wall.CurrentGeneration) = (null, null, 0);
        await db.SaveChangesAsync();
    }

    private async Task AddTheRightPhotoAsync()
    {
        await using var db = Harness.CreateContext();
        var scan = await db.WallScans.FirstAsync(x => x.CaptureId == Scan.ScanId);
        var hash = new string('0', 64);
        scan.ManifestJson = $$"""
            {"schemaVersion": "blocwerk-scan/1", "scanId": "{{Scan.ScanId}}",
             "files": [{"name": "{{ScanImportScenario.Photo}}", "bytes": 3, "sha256": "{{hash}}"}, {"name": "{{RightPhoto}}", "bytes": 3, "sha256": "{{hash}}"}],
             "panelPhotos": [{"file": "{{ScanImportScenario.Photo}}", "col": 0, "row": 0}, {"file": "{{RightPhoto}}", "col": 1, "row": 0}]}
            """;
        await db.SaveChangesAsync();
    }
}
