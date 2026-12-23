// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Capture.ScanImport;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Runners;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.ScanCarry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>
/// A wall with an active model and real update services (<see cref="ScanUpdateWall"/>), a received scan with one photo
/// (<c>IMG_A</c>) whose job is queued, and the processing service with a real result importer.
/// </summary>
internal sealed class ScanImportScenario : IDisposable
{
    public const string Photo = "photos/IMG_A.heic";

    private readonly string storeDir = Path.Combine(Path.GetTempPath(), "bwk-scan-import", Guid.NewGuid().ToString("N"));

    /// <summary>What the importer logged: the reason of a failure that the scan does not repeat.</summary>
    public CapturingLogger<ScanResultImporter> Log { get; } = new();

    private ScanImportScenario(WallTestHarness harness, ScanUpdateWall wall)
    {
        Harness = harness;
        Wall = wall;
        var settings = new BlocwerkSettings();
        settings.WallImage.StoragePath = storeDir;
        Files = new FileSystemCaptureFileStore(settings);
        Queue = new GpuJobQueue(
            harness.RootContextFactory, Files, new WallCaptureQueue(), new GpuRunnerOptions { ClaimWait = TimeSpan.Zero }, new GpuJobSignal(),
            NullLogger<GpuJobQueue>.Instance);
        var update = new ScanUpdateImporter(
            harness.DbContextFactory, new WallRefreshQueue(), new Capture.ScanImport.Viewer.ScanViewerImporter(harness.DbContextFactory, Files),
            new ScanPointCloud(harness.DbContextFactory, Files));
        Importer = new ScanResultImporter(harness.DbContextFactory, Files, Actors, update, Log, Push);
        Service = new WallScanProcessService(
            harness.DbContextFactory, harness.CurrentUser, Files, Queue, NullLogger<WallScanProcessService>.Instance,
            uploadOptions: new ScanUploadOptions { CreateEnabled = true }, resultImporter: Importer);
    }

    public const string ModelWithFacet =
        "{\"segments\":[{\"facets\":[{\"id\":\"0\",\"origin\":[0,0,0],\"u\":[1,0,0],\"v\":[0,0,1]}]}]}";

    public WallTestHarness Harness { get; }

    public ScanUpdateWall Wall { get; }

    public ICaptureFileStore Files { get; }

    public GpuJobQueue Queue { get; }

    public RecordingActorFactory Actors { get; } = new();

    public IPushNotificationService Push { get; } = Substitute.For<IPushNotificationService>();

    public ScanResultImporter Importer { get; }

    public WallScanProcessService Service { get; }

    public Guid ScanId { get; } = Guid.NewGuid();

    public Guid JobId { get; private set; }

    public ScanJobDocument Job { get; private set; } = null!;

    public static async Task<ScanImportScenario> CreateAsync(WallTestHarness harness, bool start = true, IHoldOverlapMatcher? matcher = null)
    {
        var wall = await ScanUpdateWall.SeedAsync(harness, matcher);
        var scenario = new ScanImportScenario(harness, wall);
        scenario.Actors.Actors = new WallRefreshActors(null!, null!, wall.Service, wall.Sessions, null);
        await scenario.SeedScanAsync();
        await scenario.GiveTheModelItsFacetAsync();
        if (!start)
        {
            return scenario;
        }

        scenario.JobId = await scenario.Service.StartAsync(wall.WallId, scenario.ScanId, null, CancellationToken.None);
        scenario.Job = new ScanJobFiles(scenario.Files).Read(await scenario.JobAsync());
        return scenario;
    }

    /// <summary>The pipeline output for the job, zipped (<paramref name="spoil"/> changes it first).</summary>
    public Stream ResultZip(Action<ScanResultZip>? spoil = null)
    {
        var zip = ScanResultZip.Pipeline(Job);
        spoil?.Invoke(zip);
        return File.OpenRead(zip.Write(Path.Combine(storeDir, "uploads", $"{Guid.NewGuid():N}.zip")));
    }

    /// <summary>Makes the job one from before the numbered photo names: its files name the photo as uploaded.</summary>
    public void NameThePhotoAsUploaded()
    {
        Job = Job with { Photos = [new ScanJobPhoto(Photo, "IMG_A", 0, 0)] };
        new ScanJobFiles(Files).Keep(Job);
    }

    public async Task<GpuJob> JobAsync()
    {
        await using var db = Harness.CreateContext();
        return await db.GpuJobs.IgnoreQueryFilters().AsNoTracking().OrderByDescending(j => j.CreatedAt).FirstAsync(j => j.CaptureId == ScanId);
    }

    public async Task<WallCapture> CaptureAsync()
    {
        await using var db = Harness.CreateContext();
        return await db.WallCaptures.IgnoreQueryFilters().AsNoTracking().FirstAsync(c => c.Id == ScanId);
    }

    public void Dispose()
    {
        if (Directory.Exists(storeDir))
        {
            Directory.Delete(storeDir, recursive: true);
        }
    }

    /// <summary>Facet "0", which the wall's holds sit on: a start by holds counts the holds on the model's facets.</summary>
    private async Task GiveTheModelItsFacetAsync()
    {
        await using var db = Harness.CreateContext();
        (await db.WallGeometryModels.IgnoreQueryFilters().SingleAsync(m => m.Id == Wall.ModelId)).Json =
            ModelWithFacet;
        await db.SaveChangesAsync();
    }

    private async Task SeedScanAsync()
    {
        var manifest = $$"""
            {"schemaVersion": "blocwerk-scan/1", "scanId": "{{ScanId}}",
             "files": [{"name": "{{Photo}}", "bytes": 3, "sha256": "{{new string('0', 64)}}"}],
             "panelPhotos": [{"file": "{{Photo}}", "col": 0, "row": 0}]}
            """;
        await using var db = Harness.CreateContext();
        db.WallCaptures.Add(new WallCapture
        {
            Id = ScanId, WallId = Wall.WallId, CreatedByUserId = Harness.Owner.Id, Status = WallCaptureStatus.Received,
            GeometryMode = WallCaptureGeometryMode.Device, Stage = WallScanService.ReceivedStage,
        });
        db.WallScans.Add(new WallScan { CaptureId = ScanId, SchemaVersion = "blocwerk-scan/1", ManifestJson = manifest, ReceivedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
    }
}
