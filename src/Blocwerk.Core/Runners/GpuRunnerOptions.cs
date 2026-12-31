// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace Blocwerk.Core.Runners;

/// <summary>When a capture's photo-real view goes to a 3D runner instead of the all-in-one splat worker.</summary>
public enum GpuRunnerMode
{
    /// <summary>A runner when one that may train this wall at this quality is online now; else the all-in-one worker.</summary>
    Auto,

    /// <summary>Always prepare on the server and queue for a runner (the splat worker runs without a GPU).</summary>
    Always,

    /// <summary>Never: the splat worker trains itself (the pre-runner behaviour); the runner API is not mapped.</summary>
    Off,
}

/// <summary>
/// Settings of the runner job queue, from <c>Blocwerk:Runners:*</c> or <c>RUNNERS__*</c> (<c>RUNNERS__MODE</c>,
/// <c>RUNNERS__MAXRESULTMB</c>, <c>RUNNERS__MAXBUNDLEMB</c>, <c>RUNNERS__MAXATTEMPTS</c>, <c>RUNNERS__MAXLOSTLEASES</c>,
/// <c>RUNNERS__MAXJOBHOURS</c>, <c>RUNNERS__QUEUEDJOBDAYS</c>, <c>RUNNERS__MAXCONCURRENTUPLOADS</c>,
/// <c>RUNNERS__MAXUPLOADMINUTES</c>, <c>RUNNERS__MINFREEDISKMB</c>, <c>RUNNERS__MAXRESULTSPLATS</c>,
/// <c>RUNNERS__MAXRUNNERSPERUSER</c>, <c>RUNNERS__PREVIEWS</c>, <c>RUNNERS__HOLDS</c>, <c>RUNNERS__HOLDSCLAIMMINUTES</c>,
/// <c>RUNNERS__HOLDSMAXMINUTES</c>, <c>RUNNERS__PREPAREMEMORYMB</c>, <c>RUNNERS__FINISHMEMORYMB</c>, <c>RUNNERS__PREPAREMAXHOURS</c>,
/// <c>RUNNERS__MARKERLESSQUEUEDDAYS</c>) and <c>SPLATSERVICE__ONRUNNERS</c>.
/// </summary>
public sealed class GpuRunnerOptions
{
    /// <summary>Whether (and when) to use runners; see <see cref="GpuRunnerMode"/>.</summary>
    public GpuRunnerMode Mode { get; init; } = GpuRunnerMode.Auto;

    /// <summary>A runner is "online" when its last call is at most this old.</summary>
    public TimeSpan OnlineWindow { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>How long a claim holds without a progress report.</summary>
    public TimeSpan Lease { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>How much earlier one priority step sorts a 3D or scan job (<c>RUNNERS__PRIORITYSTEPHOURS</c>).</summary>
    public TimeSpan PriorityStep { get; init; } = TimeSpan.FromHours(6);

    /// <summary>Longest a claim may run, heartbeats or not: past it the lease is not renewed and the claim costs an attempt.</summary>
    public TimeSpan MaxJobDuration { get; init; } = TimeSpan.FromHours(6);

    /// <summary>How long a job may wait for a runner before it is cancelled and its bundle (photo copies) deleted.</summary>
    public TimeSpan QueuedLifetime { get; init; } = TimeSpan.FromDays(14);

    /// <summary>Training failures a runner may report before the job fails for good.</summary>
    public int MaxAttempts { get; init; } = 3;

    /// <summary>Claims a job may lose to vanished runners (reboot, sleep, network) before it fails for good.</summary>
    public int MaxLostLeases { get; init; } = 10;

    /// <summary>Shutdowns that give a job back for free; each further one costs a training attempt.</summary>
    public int MaxFreeShutdowns { get; init; } = 5;

    /// <summary>Re-attaches after a runner restart that are free per job; each further one costs a lost lease.</summary>
    public int MaxReattaches { get; init; } = 10;

    /// <summary>Budget-free hand-backs (shutdowns that kept their progress, pauses) per job; further ones count as shutdowns.</summary>
    public int MaxPauses { get; init; } = 50;

    /// <summary>
    /// Owner pauses that hand a job back without an advanced checkpoint stay free only while the job has had fewer pauses
    /// than this; later ones count as shutdowns (a runner paused and resumed in a loop cannot hold a job forever).
    /// </summary>
    public int MaxStalledPauses { get; init; } = 5;

    /// <summary>Active (not revoked) runners one user may own.</summary>
    public int MaxRunnersPerUser { get; init; } = 10;

    /// <summary>How long <c>claim</c> waits for work before answering 204.</summary>
    public TimeSpan ClaimWait { get; init; } = TimeSpan.FromSeconds(25);

    /// <summary>Largest trained splat a runner may upload (after gzip decoding).</summary>
    public long MaxResultBytes { get; init; } = 2048L * 1024 * 1024;

    /// <summary>Most splats (PLY vertices / SPZ points) an uploaded result may have.</summary>
    public long MaxResultSplats { get; init; } = 12_000_000;

    /// <summary>Result uploads the whole server accepts at once (one per job in any case).</summary>
    public int MaxConcurrentUploads { get; init; } = 2;

    /// <summary>Longest a result upload may stream.</summary>
    public TimeSpan MaxUploadDuration { get; init; } = TimeSpan.FromHours(2);

    /// <summary>Free space the capture store must keep: an upload is refused below it, and aborted when it drops below it.</summary>
    public long MinFreeDiskBytes { get; init; } = 5L * 1024 * 1024 * 1024;

    /// <summary>A gzip upload is aborted when decoded / encoded bytes exceed this, once past <see cref="GzipRatioGraceBytes"/>.</summary>
    public int MaxGzipRatio { get; init; } = 50;

    /// <summary>Decoded bytes a gzip upload may produce before <see cref="MaxGzipRatio"/> applies.</summary>
    public long GzipRatioGraceBytes { get; init; } = 64L * 1024 * 1024;

    /// <summary>Largest training bundle taken from the splat worker (ultra: 4096 px photos plus video frames).</summary>
    public long MaxBundleBytes { get; init; } = 6144L * 1024 * 1024;

    /// <summary>How often the sweep requeues expired leases and refreshes the waiting jobs' text.</summary>
    public TimeSpan SweepInterval { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Whether runners upload intermediate splats while they train (<c>RUNNERS__PREVIEWS</c>, default on): each is
    /// finished and installed as a preview until the final result replaces it.
    /// </summary>
    public bool Previews { get; init; } = true;

    /// <summary>Whether previews are taken: <see cref="Previews"/>, but never on runners only (<see cref="SplatOnRunners"/>), which finish no previews.</summary>
    public bool PreviewsActive => Previews && !SplatOnRunners;

    /// <summary>The earliest step a preview is taken at (earlier ones are a blur, not worth a finish on the server).</summary>
    public const int MinPreviewStep = 3000;

    /// <summary>The largest total step count a preview may claim (the runner picks it; the server bounds it).</summary>
    public const int MaxPreviewTotalSteps = 200_000;

    /// <summary>How many previews of one job are taken (<c>RUNNERS__MAXPREVIEWSPERJOB</c>); more are refused (422, the runner skips them).</summary>
    public int MaxPreviewsPerJob { get; init; } = 4;

    /// <summary>The least training steps between two previews of a job (<c>RUNNERS__MINPREVIEWSTEPGAP</c>).</summary>
    public int MinPreviewStepGap { get; init; } = 2000;

    /// <summary>The least time between two previews of a job (<c>RUNNERS__MINPREVIEWINTERVALSECONDS</c>).</summary>
    public TimeSpan MinPreviewInterval { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>The largest preview upload, decoded (<c>RUNNERS__MAXPREVIEWMB</c>); a preview is never the final result.</summary>
    public long MaxPreviewBytes { get; init; } = 1024L * 1024 * 1024;

    /// <summary>
    /// Whether the hold proposal search after a capture sends its detection to a runner that advertises <c>detect-holds</c>
    /// (<c>RUNNERS__HOLDS</c>, default on). Off, or with no such runner online, the app detects the holds itself as before.
    /// </summary>
    public bool HoldsOnRunners { get; init; } = true;

    /// <summary>
    /// How long a hold detection job may wait for a runner to claim it (<c>RUNNERS__HOLDSCLAIMMINUTES</c>, default 10) before
    /// the search cancels it and detects in the app; also how long it may wait again after a runner handed it back.
    /// </summary>
    public TimeSpan HoldsClaimWait { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The longest the search waits for a runner's hold detection overall (<c>RUNNERS__HOLDSMAXMINUTES</c>, default 180); past
    /// it the job is cancelled and the app detects the holds itself.
    /// </summary>
    public TimeSpan HoldsMaxWait { get; init; } = TimeSpan.FromHours(3);

    /// <summary>How often the search looks at its hold detection job while it waits.</summary>
    public TimeSpan HoldsPollInterval { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Whether the splat worker's prepare and finish halves run on 3D runners (<c>SPLATSERVICE__ONRUNNERS</c>, default off).
    /// Off, queued <see cref="Entities.GpuJobKind.SplatPrepare"/> / <see cref="Entities.GpuJobKind.SplatFinish"/> jobs are
    /// cancelled by the sweep (the rollback clean-up). This is the only place the setting is read: whatever decides to queue
    /// these jobs (the capture pipeline's factory) takes it from this singleton, so the two can never disagree.
    /// </summary>
    public bool SplatOnRunners { get; init; }

    /// <summary>The memory a <c>splat-prepare</c> job needs on a runner, MB, when the job names none (<c>RUNNERS__PREPAREMEMORYMB</c>).</summary>
    public int PrepareMemoryMb { get; init; } = 6144;

    /// <summary>The memory a <c>splat-finish</c> job needs on a runner, MB, when the job names none (<c>RUNNERS__FINISHMEMORYMB</c>).</summary>
    public int FinishMemoryMb { get; init; } = 3072;

    /// <summary>Longest a <c>splat-prepare</c> claim may run (<c>RUNNERS__PREPAREMAXHOURS</c>): reconstructing a big wall outlasts a training.</summary>
    public TimeSpan PrepareMaxJobDuration { get; init; } = TimeSpan.FromHours(10);

    /// <summary>Longest a <c>process-scan</c> claim may run (<c>RUNNERS__SCANMAXHOURS</c>): a whole scan took up to 6 h on a home PC.</summary>
    public TimeSpan ScanMaxJobDuration { get; init; } = TimeSpan.FromHours(14);

    /// <summary>How long a markerless capture's <c>splat-prepare</c> may wait for a runner (<c>RUNNERS__MARKERLESSQUEUEDDAYS</c>); the capture is blocked meanwhile.</summary>
    public TimeSpan MarkerlessQueuedLifetime { get; init; } = TimeSpan.FromDays(3);

    /// <summary>
    /// The largest <c>splat-prepare</c> result: the training bundle (<see cref="MaxBundleBytes"/>), <c>sparse.zip</c> (512 MiB) and
    /// the small rest (64 MiB). A <c>splat-finish</c> result is bound by <see cref="MaxResultBytes"/>, like a trained splat.
    /// </summary>
    public long MaxPrepareResultBytes => MaxBundleBytes + (512L + 64) * 1024 * 1024;

    /// <summary>The largest result upload of a job of <paramref name="kind"/> (decoded).</summary>
    public long MaxUploadBytes(Entities.GpuJobKind kind) => kind switch
    {
        Entities.GpuJobKind.SplatPrepare => MaxPrepareResultBytes,
        Entities.GpuJobKind.ProcessScan => Capture.Scan.Processing.ScanResultNames.MaxZipBytes,
        _ => MaxResultBytes,
    };

    public static GpuRunnerOptions Bind(IConfiguration? configuration)
    {
        var d = new GpuRunnerOptions();
        return new GpuRunnerOptions
        {
            Mode = Enum.TryParse<GpuRunnerMode>(Read(configuration, "Mode"), ignoreCase: true, out var m) ? m : d.Mode,
            MaxResultBytes = Megabytes(configuration, "MaxResultMb", 16 * 1024) ?? d.MaxResultBytes,
            MaxBundleBytes = Megabytes(configuration, "MaxBundleMb", 64 * 1024) ?? d.MaxBundleBytes,
            MaxAttempts = Int(configuration, "MaxAttempts", 1, 100) ?? d.MaxAttempts,
            MaxLostLeases = Int(configuration, "MaxLostLeases", 1, 1000) ?? d.MaxLostLeases,
            MaxJobDuration = Int(configuration, "MaxJobHours", 1, 168) is { } h ? TimeSpan.FromHours(h) : d.MaxJobDuration,
            QueuedLifetime = Int(configuration, "QueuedJobDays", 1, 365) is { } days ? TimeSpan.FromDays(days) : d.QueuedLifetime,
            MaxConcurrentUploads = Int(configuration, "MaxConcurrentUploads", 1, 32) ?? d.MaxConcurrentUploads,
            MaxUploadDuration = Int(configuration, "MaxUploadMinutes", 1, 24 * 60) is { } min ? TimeSpan.FromMinutes(min) : d.MaxUploadDuration,
            MinFreeDiskBytes = Megabytes(configuration, "MinFreeDiskMb", 1024 * 1024) ?? d.MinFreeDiskBytes,
            MaxResultSplats = Int(configuration, "MaxResultSplats", 1000, 100_000_000) ?? d.MaxResultSplats,
            MaxRunnersPerUser = Int(configuration, "MaxRunnersPerUser", 1, 1000) ?? d.MaxRunnersPerUser,
            MaxPreviewsPerJob = Int(configuration, "MaxPreviewsPerJob", 1, 50) ?? d.MaxPreviewsPerJob,
            MinPreviewStepGap = Int(configuration, "MinPreviewStepGap", 1, 100_000) ?? d.MinPreviewStepGap,
            MinPreviewInterval = Int(configuration, "MinPreviewIntervalSeconds", 0, 3600) is { } secs ? TimeSpan.FromSeconds(secs) : d.MinPreviewInterval,
            MaxPreviewBytes = Megabytes(configuration, "MaxPreviewMb", 16 * 1024) ?? d.MaxPreviewBytes,
            PriorityStep = Int(configuration, "PriorityStepHours", 1, 168) is { } step ? TimeSpan.FromHours(step) : d.PriorityStep,
            Previews = bool.TryParse(Read(configuration, "Previews"), out var previews) ? previews : d.Previews,
            HoldsOnRunners = bool.TryParse(Read(configuration, "Holds"), out var holds) ? holds : d.HoldsOnRunners,
            HoldsClaimWait = Int(configuration, "HoldsClaimMinutes", 1, 24 * 60) is { } claim ? TimeSpan.FromMinutes(claim) : d.HoldsClaimWait,
            HoldsMaxWait = Int(configuration, "HoldsMaxMinutes", 1, 7 * 24 * 60) is { } most ? TimeSpan.FromMinutes(most) : d.HoldsMaxWait,
            SplatOnRunners = bool.TryParse(
                configuration?["Blocwerk:SplatService:OnRunners"] ?? Environment.GetEnvironmentVariable("SPLATSERVICE__ONRUNNERS"), out var onRunners) && onRunners,
            PrepareMemoryMb = Int(configuration, "PrepareMemoryMb", 1, 10_000_000) ?? d.PrepareMemoryMb,
            FinishMemoryMb = Int(configuration, "FinishMemoryMb", 1, 10_000_000) ?? d.FinishMemoryMb,
            PrepareMaxJobDuration = Int(configuration, "PrepareMaxHours", 1, 168) is { } prepareHours ? TimeSpan.FromHours(prepareHours) : d.PrepareMaxJobDuration,
            ScanMaxJobDuration = Int(configuration, "ScanMaxHours", 1, 168) is { } scanHours ? TimeSpan.FromHours(scanHours) : d.ScanMaxJobDuration,
            MarkerlessQueuedLifetime = Int(configuration, "MarkerlessQueuedDays", 1, 365) is { } markerless ? TimeSpan.FromDays(markerless) : d.MarkerlessQueuedLifetime,
        };
    }

    private static long? Megabytes(IConfiguration? configuration, string key, int max) =>
        Int(configuration, key, 1, max) is { } mb ? mb * 1024L * 1024 : null;

    private static int? Int(IConfiguration? configuration, string key, int min, int max) =>
        int.TryParse(Read(configuration, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) && v >= min && v <= max
            ? v
            : null;

    private static string? Read(IConfiguration? configuration, string key) =>
        configuration?[$"Blocwerk:Runners:{key}"] ?? Environment.GetEnvironmentVariable($"RUNNERS__{key.ToUpperInvariant()}");
}
