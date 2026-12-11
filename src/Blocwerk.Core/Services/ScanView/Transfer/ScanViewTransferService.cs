// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.IO.Compression;
using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services.ScanView.Transfer;

/// <inheritdoc/>
public sealed class ScanViewTransferService(
    RootDbContextFactory rootFactory,
    ICurrentUserService currentUser,
    ICaptureFileStore files,
    ILogger<ScanViewTransferService> logger) : IScanViewTransferService
{
    /// <summary>Gets or sets a step run just before an import's rows commit (tests make it fail).</summary>
    internal Func<Task>? BeforeCommit { get; set; }

    /// <summary>Gets or sets a step run once an import's commit is attempted (tests make the commit fail).</summary>
    internal Func<Task>? DuringCommit { get; set; }

    /// <inheritdoc/>
    public async Task<Guid> EnsureAdminAsync(CancellationToken ct)
    {
        var user = await currentUser.GetCurrentUserAsync() ?? throw new UnauthorizedAccessException("Sign in first.");
        await using var db = rootFactory.CreateDbContext();
        await AppAdminGuard.EnsureAppAdminAsync(db, user.Id, ct);
        return user.Id;
    }

    /// <inheritdoc/>
    public async Task<ScanViewPackage> ExportAsync(Guid wallId, Stream target, CancellationToken ct)
    {
        var userId = await EnsureAdminAsync(ct);
        await using var db = rootFactory.CreateDbContext();
        var package = await ScanViewExporter.WriteAsync(db, files, wallId, target, ct);
        logger.LogInformation(
            "Scan view export of wall {WallId} by {UserId}: {Zooms} zooms, mesh {Mesh}, {Files} files",
            wallId, userId, package.Zooms.Count, package.Mesh?.Id, package.Zooms.Sum(z => z.Files.Count) + (package.Mesh?.Files.Count ?? 0));
        return package;
    }

    /// <inheritdoc/>
    public async Task<ScanViewImportReport> ImportAsync(Stream zip, bool dryRun, CancellationToken ct)
    {
        var userId = await EnsureAdminAsync(ct);
        using var archive = new ZipArchive(zip, ZipArchiveMode.Read, leaveOpen: true);
        var package = await ReadManifestAsync(archive, ct);
        await using var db = rootFactory.CreateDbContext();
        if (package is null || !await db.Walls.IgnoreQueryFilters().AnyAsync(w => w.Id == package.WallId, ct))
        {
            return new ScanViewImportReport(dryRun, false, [], 0, [package is null ? "Not a scan view package of a known format." : $"Wall {package.WallId} is not on this instance."]);
        }

        var items = await ScanViewImportPlanner.PlanAsync(db, package, archive, ct);
        var adds = items.Where(i => i.Outcome == ScanViewImportOutcome.Add).Select(i => i.Id).ToHashSet();
        var replaced = await ScanViewImportPlanner.ReplacedZoomsAsync(db, package, adds, ct);
        var report = new ScanViewImportReport(dryRun, false, items, Count(package, adds), [], replaced);
        if (dryRun || items.Any(i => i.Outcome == ScanViewImportOutcome.Refused) || adds.Count == 0)
        {
            return report;
        }

        var writer = new ScanViewImportWriter(files, logger) { BeforeCommit = BeforeCommit, DuringCommit = DuringCommit };
        try
        {
            var written = await writer.WriteAsync(db, package, archive, adds, replaced, ct);
            logger.LogInformation(
                "Scan view import of wall {WallId} by {UserId}: {Items} added, {Replaced} zooms replaced, {Files} files", package.WallId, userId, adds.Count, replaced.Count, written);
            if (writer.KeptReplacedFiles.Count > 0)
            {
                logger.LogWarning(
                    "Scan view import of wall {WallId}: {Count} files of replaced zooms could not be deleted; the orphan sweep takes them", package.WallId, writer.KeptReplacedFiles.Count);
            }

            return report with { Applied = true, FilesWritten = written };
        }
        catch (Exception ex) when (ex is DbUpdateException or System.Data.Common.DbException or IOException or InvalidDataException or InvalidOperationException)
        {
            if (writer.CommitAttempted)
            {
                // The commit itself failed: whether it reached the database is not known here, so nothing is deleted.
                logger.LogError(ex, "Scan view import of wall {WallId}: the commit failed; its files were kept", package.WallId);
                return report with { FatalErrors = [$"The commit failed ({ex.Message}). Send the package again as a dry run: rows that did commit show as already there; files of rows that did not are swept as orphans."] };
            }

            logger.LogWarning(ex, "Scan view import of wall {WallId} failed; every file it stored was deleted again", package.WallId);
            return report with { FilesWritten = 0, ReplacedZoomIds = [], FatalErrors = [$"The import failed and was taken back (no row, no file): {ex.Message}"] };
        }
    }

    private static int Count(ScanViewPackage package, IReadOnlySet<Guid> adds) =>
        package.Zooms.Where(z => adds.Contains(z.Id)).Sum(z => z.Files.Count) + (package.Mesh is { } m && adds.Contains(m.Id) ? m.Files.Count : 0);

    private static async Task<ScanViewPackage?> ReadManifestAsync(ZipArchive archive, CancellationToken ct)
    {
        if (archive.GetEntry(ScanViewPackage.ManifestEntry) is not { } entry)
        {
            return null;
        }

        await using var stream = entry.Open();
        try
        {
            var package = await JsonSerializer.DeserializeAsync<ScanViewPackage>(stream, ScanViewExporter.Json, ct);
            return package is { Version: ScanViewPackage.CurrentVersion, Zooms: not null } && (package.Mesh is null || package.Mesh.Files is not null) && package.Zooms.All(z => z.Files is not null)
                ? package
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
