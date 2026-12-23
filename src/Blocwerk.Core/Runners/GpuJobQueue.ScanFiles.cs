// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ScanProcessing = Blocwerk.Core.Capture.Scan.Processing;

namespace Blocwerk.Core.Runners;

/// <summary>
/// A scan job's runner reads its scan's files one by one (<c>docs/scan-processing.md</c>, "Scan files"), only while it holds
/// the claim (<see cref="FindClaimedAsync"/>): the scan is not copied into a bundle. The file list comes from the stored
/// manifest, kept while the job runs (<see cref="ScanJobFileTables"/>), so tens of thousands of small requests stay cheap.
/// Its photos go out without the place they were taken at, with their own hash (<see cref="ScanPhotoPlaces"/>);
/// a scan with a photo that cannot be read is not sent at all, and its job fails. They go out under numbered names, in the
/// manifest too (<see cref="ScanPhotoNames"/>), unless the job is from before those.
/// </summary>
public sealed partial class GpuJobQueue
{
    private RunnerRefusedKeys? refusedKeys;

    /// <summary>Gets the refused keys per address, checked before any key is looked up (see <see cref="RunnerRefusedKeys"/>).</summary>
    public RunnerRefusedKeys RefusedKeys => LazyInitializer.EnsureInitialized(ref refusedKeys, () => new RunnerRefusedKeys(() => Now));

    /// <summary>The per-runner limit of the scan file routes: a scan has tens of thousands of small files.</summary>
    public RunnerCallLimiter ScanFileCalls { get; } = new(tokenLimit: 2000, tokensPerTenSeconds: 2000);

    /// <summary>Gets the file lists of the scans runners are reading (bounded; dropped when a scan job ends).</summary>
    internal ScanJobFileTables ScanJobFiles { get; } = new();

    public async Task<(RunnerJobOutcome Outcome, RunnerScanListing? Listing)> ScanListingForRunnerAsync(GpuRunner runner, Guid jobId, CancellationToken ct)
    {
        var (found, job) = await ScanJobForRunnerAsync(runner, jobId, ct);
        if (job is null)
        {
            return (found, null);
        }

        if (await ManifestForRunnerAsync(job, ct) is not { } sent)
        {
            return (await ScanGoneAsync(job, ct), null);
        }

        var manifest = Encoding.UTF8.GetBytes(sent);
        if (await FileTableAsync(job, ct) is not { } table)
        {
            return (RunnerJobOutcome.Over, null);
        }

        var listed = table.Select(f => new RunnerScanFile(f.Key, f.Value.Bytes ?? 0, f.Value.Sha256!.ToLowerInvariant())).OrderBy(f => f.Name, StringComparer.Ordinal).ToList();
        return (RunnerJobOutcome.Ok, new RunnerScanListing(job.CaptureId, manifest.LongLength, Convert.ToHexStringLower(SHA256.HashData(manifest)), listed));
    }

    public async Task<(RunnerJobOutcome Outcome, string? Manifest)> ScanManifestForRunnerAsync(GpuRunner runner, Guid jobId, CancellationToken ct)
    {
        var (found, job) = await ScanJobForRunnerAsync(runner, jobId, ct);
        if (job is null)
        {
            return (found, null);
        }

        return await ManifestForRunnerAsync(job, ct) is { } manifest ? (RunnerJobOutcome.Ok, manifest) : (await ScanGoneAsync(job, ct), null);
    }

    /// <summary>
    /// The path and hash of one file of the claimed job's scan, by the name the listing gives it;
    /// <see cref="RunnerJobOutcome.NotYours"/> for any other name. A listed file missing on the server fails the job at once (no runner could process it).
    /// </summary>
    public async Task<(RunnerJobOutcome Outcome, string? Path, string? Sha256)> ScanFileForRunnerAsync(
        GpuRunner runner, Guid jobId, string name, CancellationToken ct)
    {
        var (found, job) = await ScanJobForRunnerAsync(runner, jobId, ct);
        if (job is null)
        {
            return (found, null, null);
        }

        if (await FileTableAsync(job, ct) is not { } table)
        {
            return (RunnerJobOutcome.Over, null, null);
        }

        if (!table.TryGetValue(name, out var entry) || ScanFileNames.KindOf(name) == ScanFileKind.Invalid)
        {
            return (RunnerJobOutcome.NotYours, null, null);
        }

        var path = new ScanStorage(files).FilePath(job.CaptureId, entry.Name!);
        if (File.Exists(path) && new FileInfo(path).Length == entry.Bytes)
        {
            return (RunnerJobOutcome.Ok, path, entry.Sha256!.ToLowerInvariant());
        }

        logger.LogError("Scan job {JobId}: {File} of scan {ScanId} is missing on the server; the job fails", job.Id, entry.Name, job.CaptureId);
        await using var db = dbContextFactory.CreateDbContext();
        var released = await ReleaseAsync(db, job, ReleaseKind.Fatal, RunnerFailureWords.FileMissing, ct, ownReason: $"the scan's file {entry.Name} is missing on the server", retryHelps: false);
        return (released ? RunnerJobOutcome.Over : RunnerJobOutcome.Gone, null, null);
    }

    /// <summary>
    /// Those of <paramref name="scanIds"/> that a scan job is waiting or running for, on any runner. A runner asks before it
    /// removes what an earlier job left there. Not limited to the walls it serves: a wrong "no" would cost hours of work.
    /// </summary>
    public async Task<IReadOnlyList<Guid>> WaitingScansAsync(IReadOnlyList<Guid> scanIds, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var jobs = await db.GpuJobs.AsNoTracking()
            .Where(j => j.Kind == GpuJobKind.ProcessScan
                        && (j.Status == GpuJobStatus.Queued || j.Status == GpuJobStatus.Claimed || j.Status == GpuJobStatus.Running)
                        && scanIds.Contains(j.CaptureId))
            .Select(j => j.CaptureId).Distinct().ToListAsync(ct);
        return jobs;
    }

    /// <summary>The job's scan was removed while it ran (no manifest left): the job fails at once; no runner could process it.</summary>
    private async Task<RunnerJobOutcome> ScanGoneAsync(GpuJob job, CancellationToken ct)
    {
        logger.LogWarning("Scan job {JobId}: scan {ScanId} is gone from the server; the job fails", job.Id, job.CaptureId);
        await using var db = dbContextFactory.CreateDbContext();
        var released = await ReleaseAsync(db, job, ReleaseKind.Fatal, RunnerFailureWords.ScanRemoved, ct, retryHelps: false);
        return released ? RunnerJobOutcome.Over : RunnerJobOutcome.Gone;
    }

    private async Task<(RunnerJobOutcome Outcome, GpuJob? Job)> ScanJobForRunnerAsync(GpuRunner runner, Guid jobId, CancellationToken ct)
    {
        var (found, job) = await FindClaimedAsync(runner, jobId, ct);
        return found != RunnerJobOutcome.Ok || job is null ? (found, null)
            : job.Kind != GpuJobKind.ProcessScan ? (RunnerJobOutcome.NotYours, null)
            : (RunnerJobOutcome.Ok, job);
    }

    private async Task<string?> ManifestAsync(Guid scanId, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        return await db.WallScans.AsNoTracking().Where(s => s.CaptureId == scanId).Select(s => s.ManifestJson).FirstOrDefaultAsync(ct);
    }

    /// <summary>The manifest as the job's runner gets it: with the photos' numbered names, for an old job as uploaded.</summary>
    private async Task<string?> ManifestForRunnerAsync(GpuJob job, CancellationToken ct)
    {
        var stored = await ManifestAsync(job.CaptureId, ct);
        if (stored is null || new ScanProcessing.ScanJobFiles(files).HasUploadedNames(job))
        {
            return stored;
        }

        var listed = JsonSerializer.Deserialize<ScanManifestFiles>(stored, CapturePackageFiles.Json);
        return ScanPhotoNames.InManifest(stored, ScanPhotoNames.Numbered((listed?.Files ?? []).Concat(listed?.RawFiles ?? []).Select(f => f.Name)));
    }

    /// <summary>The files a runner may have; null when a photo cannot be read: the job has failed with that reason then.</summary>
    private async Task<IReadOnlyDictionary<string, ScanFileEntry>?> FileTableAsync(GpuJob job, CancellationToken ct)
    {
        var scanId = job.CaptureId;
        try
        {
            return await ScanJobFiles.GetAsync(
                job.Id,
                () => ManifestAsync(scanId, ct),
                listed => ScanPhotoPlaces.ForRunnerAsync(new ScanStorage(files), scanId, listed, ct),
                numberPhotos: () => !new ScanProcessing.ScanJobFiles(files).HasUploadedNames(job));
        }
        catch (ScanPhotoUnreadableException ex)
        {
            logger.LogWarning("Scan job {JobId}: {Reason}", job.Id, ex.Message);
            await using var db = dbContextFactory.CreateDbContext();
            await ReleaseAsync(db, job, ReleaseKind.Fatal, ex.Message, ct, retryHelps: false);
            return null;
        }
    }
}
