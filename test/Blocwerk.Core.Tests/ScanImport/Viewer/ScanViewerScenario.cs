// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Assets.Resolution;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.ScanImport;
using Blocwerk.Core.Capture.ScanImport.Viewer;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.ScanView;
using Blocwerk.Core.Tests.ScanCarry;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.ScanImport.Viewer;

/// <summary>
/// The Attic of <see cref="ScanUpdateWall"/> (one panel, Scan mode), a capture store on disk, and the viewer importer: stage
/// a scan's photos, store its viewer folder with them, then apply or discard the update and read what the viewer gets.
/// </summary>
internal sealed class ScanViewerScenario : IDisposable
{
    private readonly string storage = Path.Combine(Path.GetTempPath(), "bwk-scan-viewer", Guid.NewGuid().ToString("N"));

    private ScanViewerScenario(WallTestHarness harness, ScanUpdateWall wall, Func<ICaptureFileStore, ICaptureFileStore>? files)
    {
        Harness = harness;
        Wall = wall;
        var settings = new BlocwerkSettings();
        settings.WallImage.StoragePath = storage;
        Store = new FileSystemCaptureFileStore(settings);
        Importer = new ScanViewerImporter(harness.DbContextFactory, files is null ? Store : files(Store));
        Folder = Path.Combine(storage, "pipeline");
    }

    public WallTestHarness Harness { get; }

    public ScanUpdateWall Wall { get; }

    public FileSystemCaptureFileStore Store { get; }

    public ScanViewerImporter Importer { get; }

    /// <summary>Gets where made-up pipeline folders go.</summary>
    public string Folder { get; }

    public Guid WallId => Wall.WallId;

    /// <summary>Seeds the wall and builds the importer around it.</summary>
    /// <param name="postgres">A PostgreSQL database instead of SQLite.</param>
    /// <param name="files">A store to write through instead of <see cref="Store"/> (to make writes fail).</param>
    public static async Task<ScanViewerScenario> CreateAsync(PostgresTestDatabase? postgres = null, Func<ICaptureFileStore, ICaptureFileStore>? files = null)
    {
        var harness = new WallTestHarness(postgres);
        var wall = await ScanUpdateWall.SeedAsync(harness);

        // The wall's model is older than its scans, as on a real wall: undo hides a model made within a day of the update.
        await using (var db = harness.CreateContext())
        {
            (await db.WallGeometryModels.SingleAsync(m => m.Id == wall.ModelId)).CreatedAt = DateTimeOffset.UtcNow.AddDays(-30);
            await db.SaveChangesAsync();
        }
        return new ScanViewerScenario(harness, wall, files);
    }

    /// <summary>Stages the scan's photos, one per column of row 0.</summary>
    public Task StageAsync(params byte[][] photos) => Wall.Service.StageScanAsync(
        WallId,
        photos.Select((p, col) => new BigUpdatePhoto(p, "image/jpeg", col, 0, (x, y) => new ScanPlanePoint("0", x * 4000, (1 - y) * 4000))).ToList(),
        Wall.ModelId);

    public Task<ScanViewerImportResult> ImportAsync(string pipelineFolder) => ImportViewerAsync(Path.Combine(pipelineFolder, "viewer"));

    public Task<ScanViewerImportResult> ImportViewerAsync(string viewerFolder) =>
        Importer.StageAsync(ScanViewerFolder.LoadViewer(viewerFolder)!, WallId, Wall.Service, CancellationToken.None);

    /// <summary>Applies the update with its default decisions.</summary>
    public async Task ApplyAsync()
    {
        await Wall.RecordAsync(await Wall.Service.ResumeAsync(WallId));
        await Wall.ApplyAsync();
    }

    public Task DiscardAsync() => Wall.Service.DiscardAsync(WallId);

    /// <summary>Undoes the last applied update, as the undo card does.</summary>
    public async Task UndoAsync()
    {
        var undo = new WallUndoService(Harness.DbContextFactory, Harness.CurrentUser, NullLogger<WallUndoService>.Instance);
        var preview = (await undo.PreviewAsync(WallId))!;
        await undo.UndoAsync(WallId, preview.RecordId, preview.Version);
    }

    /// <summary>Runs the capture sweep with no grace for orphans and no dry run.</summary>
    public Task SweepAsync() =>
        new WallCaptureSweeper(Harness.RootContextFactory, Store, new WallCapturePipelineOptions { OrphanGrace = TimeSpan.Zero, RetentionDryRun = false }, NullLogger<WallCaptureSweeper>.Instance)
            .SweepAsync(CancellationToken.None);

    /// <summary>The stored names the scan view rows point at.</summary>
    public async Task<List<string>> ReferencedFilesAsync()
    {
        await using var db = Harness.CreateContext();
        return await db.WallScanFiles.Select(f => f.StoredPath).ToListAsync();
    }

    /// <summary>What the owner's viewer gets.</summary>
    public Task<ScanViewDocument?> ReadAsync() => new ScanViewService(Harness.DbContextFactory, Harness.CurrentUser).GetAsync(WallId);

    /// <summary>The bytes the file route serves for <paramref name="hex"/>, or null when it serves none.</summary>
    public async Task<byte[]?> ServeAsync(string hex)
    {
        await using var db = Harness.CreateContext();
        var asset = await AssetFileLookups.ScanFileAsync(db, Store, WallId, ContentHash.FromHex(hex)!, CancellationToken.None);
        return asset?.PhysicalPath is { } path ? await File.ReadAllBytesAsync(path) : null;
    }

    /// <summary>The files in the capture store (temp files left out).</summary>
    public List<string> StoredFiles()
    {
        var root = Path.Combine(storage, "captures");
        return Directory.Exists(root) ? [.. Directory.EnumerateFiles(root).Select(Path.GetFileName).OfType<string>()] : [];
    }

    public void Dispose()
    {
        Harness.Dispose();
        if (Directory.Exists(storage))
        {
            Directory.Delete(storage, recursive: true);
        }
    }
}
