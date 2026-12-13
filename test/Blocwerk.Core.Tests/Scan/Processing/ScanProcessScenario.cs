// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>A <see cref="ScanScenario"/> with the runner queue and the scan processing service over the same store.</summary>
internal sealed class ScanProcessScenario : IDisposable
{
    /// <summary>A model with one sheet, so a wall with its markers on is placed by them and needs no holds.</summary>
    public const string ModelJson = "{\"segments\":[],\"markers\":[{}]}";

    public ScanProcessScenario(
        WallTestHarness harness, IKioskContext? kiosk = null, GpuRunnerOptions? options = null, ScanUploadOptions? uploads = null)
    {
        Scans = new ScanScenario(harness, kiosk, uploads);
        Clock = new MutableTestClock(new DateTimeOffset(2026, 12, 5, 12, 0, 0, TimeSpan.Zero));
        Queue = new GpuJobQueue(
            harness.RootContextFactory, Scans.Files, new WallCaptureQueue(), options ?? new GpuRunnerOptions { ClaimWait = TimeSpan.Zero },
            new GpuJobSignal(), NullLogger<GpuJobQueue>.Instance, clock: Clock);
        Service = new WallScanProcessService(
            harness.DbContextFactory, harness.CurrentUser, Scans.Files, Queue, NullLogger<WallScanProcessService>.Instance, kiosk, uploads);
    }

    public WallTestHarness Harness => Scans.Harness;

    public ScanScenario Scans { get; }

    public MutableTestClock Clock { get; }

    public GpuJobQueue Queue { get; }

    public WallScanProcessService Service { get; }

    /// <summary>Seeds the scan wall with an active model and receives a package with two photos; answers the scan id.</summary>
    public async Task<Guid> ReceivePhotoScanAsync(bool withModel = true, bool seed = true)
    {
        if (seed)
        {
            await Scans.SeedScanWallAsync();
        }

        if (withModel && seed)
        {
            await using var db = Harness.CreateContext();
            db.WallGeometryModels.Add(new WallGeometryModel { WallId = Harness.WallId, Json = ModelJson, Source = "test", IsActive = true });
            (await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == Harness.WallId)).GlyphsEnabled = true;
            await db.SaveChangesAsync();
        }

        var (manifest, files) = ScanPhotoPackage.Build(Harness.WallId);
        await Scans.PutMissingAsync(await Scans.Service.BeginAsync(Harness.WallId, manifest, CancellationToken.None), files);
        await Scans.Service.CommitAsync(Harness.WallId, manifest.ScanId!.Value, CancellationToken.None);
        return manifest.ScanId.Value;
    }

    public async Task<WallCapture> CaptureAsync(Guid scanId)
    {
        await using var db = Harness.CreateContext();
        return await db.WallCaptures.IgnoreQueryFilters().AsNoTracking().FirstAsync(c => c.Id == scanId);
    }

    public async Task SetStatusAsync(Guid scanId, WallCaptureStatus status)
    {
        await using var db = Harness.CreateContext();
        await db.WallCaptures.IgnoreQueryFilters().Where(c => c.Id == scanId).ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, status));
    }

    public async Task<GpuJob> JobAsync(Guid jobId)
    {
        await using var db = Harness.CreateContext();
        return await db.GpuJobs.IgnoreQueryFilters().AsNoTracking().FirstAsync(j => j.Id == jobId);
    }

    /// <summary>The zips in the capture store's top level (job bundles and results).</summary>
    public IReadOnlyList<string> StoredZips()
    {
        var folder = Path.GetDirectoryName(Scans.Files.ResolvePhysicalPath("probe.bin")!)!;
        return Directory.Exists(folder) ? Directory.GetFiles(folder, "*.zip") : [];
    }

    public void Dispose() => Scans.Dispose();
}
