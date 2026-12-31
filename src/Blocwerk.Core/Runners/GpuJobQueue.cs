// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Runners;

/// <summary>
/// The server side of the 3D runners: key authentication, the job queue (claim, lease, progress,
/// result, failure), and the hand-back of a trained splat to the capture pipeline.
/// </summary>
/// <remarks>
/// Single-instance app (like <see cref="WallCaptureQueue"/>): claims are serialised in process and
/// guarded by a conditional update, the database row is the durable truth, and the lease sweep
/// (<see cref="GpuJobSweepWorker"/>) requeues whatever a vanished runner held. A runner only ever
/// reaches ITS claimed job: every job-scoped call re-checks <c>ClaimedByRunnerId</c>.
/// </remarks>
public sealed partial class GpuJobQueue(
    RootDbContextFactory dbContextFactory,
    ICaptureFileStore files,
    WallCaptureQueue captureQueue,
    GpuRunnerOptions options,
    GpuJobSignal signal,
    ILogger<GpuJobQueue> logger,
    IDeployBusyGate? busyGate = null,
    TimeProvider? clock = null,
    DiskSpaceProbe? diskSpace = null,
    GpuPreviewQueue? previews = null,
    WallTextureRerenderQueue? textureQueue = null,
    Pulse.IWallPulse? pulse = null,
    Services.IPushNotificationService? notifications = null,
    IOnDemandComputeLauncher? onDemand = null,
    Capture.Scan.Processing.ScanResultHandoff? scanResults = null,
    IRunnerWaker? waker = null)
{
    /// <summary>nvidia-smi's total of a "12 GB" card is 12282 MB; 98 % of 12 GB, like the worker's own ultra gate.</summary>
    public const int UltraMinVramMb = 12042;

    private static readonly TimeSpan LastSeenWriteInterval = TimeSpan.FromSeconds(5);
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly DiskSpaceProbe disk = diskSpace ?? new DiskSpaceProbe();
    private readonly RunnerUploadSlots uploads = new(options.MaxConcurrentUploads);

    public GpuRunnerOptions Options => options;

    /// <summary>The queue's clock (the job times are on it).</summary>
    public TimeProvider Clock => time;

    /// <summary>The per-runner rate limit, applied after the key authenticated.</summary>
    public RunnerCallLimiter Calls { get; } = new();

    private DateTimeOffset Now => time.GetUtcNow();

    /// <summary>
    /// The runner a bearer key names, or null (unknown, malformed, revoked, or its owner deleted, the Ghost or locked
    /// out). A key not shaped like a <c>bwr_</c> key can only name the instance or the deployment runner, and only such a key
    /// names the deployment runner. Stamps last-seen.
    /// </summary>
    public async Task<GpuRunner?> AuthenticateAsync(string? token, CancellationToken ct)
    {
        var instanceKey = !GpuRunnerTokens.LooksLikeRunnerKey(token);
        if (instanceKey && !GpuRunnerTokens.LooksLikeInstanceKey(token))
        {
            return null;
        }

        var hash = GpuRunnerTokens.Hash(token!);
        await using var db = dbContextFactory.CreateDbContext();
        var runner = await db.GpuRunners.FirstOrDefaultAsync(r => r.KeyHash == hash, ct);
        if (runner is null || (instanceKey ? runner.Scope == RunnerScope.Owned : runner.Scope == RunnerScope.Deployment)
            || !GpuRunnerTokens.HashEquals(runner.KeyHash, hash) || runner.RevokedAt is not null
            || !await ActiveRunners(db).AnyAsync(r => r.Id == runner.Id, ct))
        {
            return null;
        }

        if (runner.LastSeenAt is null || Now - runner.LastSeenAt.Value > LastSeenWriteInterval)
        {
            runner.LastSeenAt = Now;
            await db.SaveChangesAsync(ct);
        }

        db.Entry(runner).State = EntityState.Detached;
        return runner;
    }

    /// <summary>Stores what the runner reports about itself; returns the capabilities it accepted (the instance runner: recognition kinds only).</summary>
    public async Task<IReadOnlyList<string>> HelloAsync(GpuRunner runner, RunnerHello hello, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var row = await db.GpuRunners.FirstAsync(r => r.Id == runner.Id, ct);
        row.GpuName = Clip(hello.GpuName, 200);
        row.VramMb = hello.VramMb is > 0 and < 10_000_000 ? hello.VramMb : null;
        row.Trainer = hello.Trainer?.Trim().ToLowerInvariant() is "gsplat" or "brush" ? hello.Trainer.Trim().ToLowerInvariant() : null;
        row.MaxQuality = AcceptedMaxQuality(hello.MaxQuality, row.Trainer, row.VramMb);
        row.MemoryBudgetMb = hello.MemoryBudgetMb is > 0 and < 10_000_000 ? hello.MemoryBudgetMb : null;
        row.RunnerVersion = Clip(hello.RunnerVersion, 64);
        row.Capabilities = RunnerCapabilities.Store(hello.Capabilities, recognitionOnly: row.Scope == RunnerScope.Instance);
        row.TexturesMemoryMb = RunnerCapabilities.Has(row.Capabilities, RunnerCapabilities.Textures) && hello.TexturesMemoryMb is > 0 and < 10_000_000
            ? hello.TexturesMemoryMb
            : null;
        var trainer = row.Trainer is null ? (hello.BrushVersion is null ? null : $"Brush {hello.BrushVersion}") : row.Trainer;
        var cuda = hello.Cuda is true ? "CUDA" : null;
        var textures = row.TexturesMemoryMb is { } mb ? $"wall textures ({Math.Max(1, mb / 1024)} GB)" : null;
        row.Platform = Clip(string.Join(" · ", new[] { hello.Platform, trainer, cuda, textures }.Where(s => !string.IsNullOrWhiteSpace(s))), 200);
        var pauseChanged = row.Paused != hello.Paused;
        row.Paused = hello.Paused;
        row.LastSeenAt = Now;
        await db.SaveChangesAsync(ct);
        if (pauseChanged || hello.Paused is not true)
        {
            // A paused runner says hello every half minute; log only when that changes.
            logger.LogInformation(
                "Runner {RunnerId} ({Name}) said hello: {Gpu}, {Vram} MB, {Trainer}, max quality {Quality}, version {Version}, paused {Paused}",
                runner.Id, runner.Name, row.GpuName, row.VramMb, row.Trainer, row.MaxQuality, row.RunnerVersion, row.Paused);
        }

        return RunnerCapabilities.Names(row.Capabilities);
    }

    /// <summary>Queues a prepared job and wakes waiting runners.</summary>
    public async Task<GpuJob> EnqueueAsync(GpuJob job, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        job.Status = GpuJobStatus.Queued;
        job.CreatedAt = Now;
        job.Stage = "waiting for a 3D runner";
        NormalizeCompute(job);
        await PlaceAsync(db, job, ct);
        db.GpuJobs.Add(job);
        await db.SaveChangesAsync(ct);
        logger.LogInformation(
            "GPU job {JobId} queued for capture {CaptureId} of wall {WallId} ({Quality}, bundle {Bytes} bytes)",
            job.Id, job.CaptureId, job.WallId, job.Quality, job.BundleBytes);
        signal.Pulse();
        return job;
    }

    /// <summary>The capture's newest GPU job, or null.</summary>
    public async Task<GpuJob?> LatestForCaptureAsync(Guid captureId, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        return await db.GpuJobs.AsNoTracking().Where(j => j.CaptureId == captureId && j.Kind == GpuJobKind.Splat)
            .OrderByDescending(j => j.CreatedAt).FirstOrDefaultAsync(ct);
    }

    /// <summary>Remembers the splat worker's finish job, so a restart resumes it.</summary>
    public async Task SetFinishJobAsync(Guid jobId, string finishJobId, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        await db.GpuJobs.Where(j => j.Id == jobId).ExecuteUpdateAsync(s => s.SetProperty(j => j.FinishJobId, finishJobId), ct);
    }

    /// <summary>
    /// Marks a finished job installed (or failed at finish) and deletes what it no longer needs. Its trained result stays
    /// as the job's leftover (<see cref="Leftover"/>) either way; an install supersedes its preview and the leftovers of the
    /// capture's older jobs.
    /// </summary>
    public async Task CloseAsync(Guid jobId, string? error, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var job = await db.GpuJobs.FirstOrDefaultAsync(j => j.Id == jobId, ct);
        if (job is null)
        {
            return;
        }

        var spent = new List<string>(new[] { job.PreviewPath }.OfType<string>());
        job.PreviewPath = null;
        job.PreviewFinishJobId = null;
        if (error is null)
        {
            // The final view supersedes any preview: the capture's view is no longer one.
            job.InstalledAt = Now;
            job.Error = null;
            job.RefinishStateJson = null;
            job.PreviewInstalledStep = null;
            spent.AddRange(new[] { job.InstalledPreviewPath }.OfType<string>());
            job.InstalledPreviewPath = null;
            spent.AddRange(await DropLeftoversAsync(db, [job.CaptureId], job.Id, ct));
        }
        else
        {
            job.Status = GpuJobStatus.Failed;
            job.Error = Clip(error, 2048);
        }

        await db.SaveChangesAsync(ct);
        DeleteSpent(job);
        foreach (var path in spent.Except(Leftover(job)))
        {
            DeleteQuietly(path, job.Id);
        }
    }

    /// <summary>
    /// The highest quality the server lets a runner claim: what it reported, but ultra only for gsplat with at least
    /// 12 GB (else max); unknown names are dropped (the runner then counts as <c>high</c>).
    /// </summary>
    internal static string? AcceptedMaxQuality(string? reported, string? trainer, int? vramMb) =>
        CaptureSplatDocuments.ParseQuality(reported) switch
        {
            null => null,
            SplatQuality.Ultra when trainer != "gsplat" || vramMb is not >= UltraMinVramMb => "max",
            { } q => CaptureSplatDocuments.QualityName(q),
        };

    internal static string? Clip(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().Length <= max ? value.Trim() : value.Trim()[..max];
}
