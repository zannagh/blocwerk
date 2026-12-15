// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;

namespace Blocwerk.Core.Runners;

/// <summary>
/// What a 3D runner advertises in <c>hello</c> (<c>capabilities</c>) and which jobs that lets it claim. A runner that
/// advertises none (every version before textures jobs) counts as <c>splat</c> only, so it never sees a textures job; a
/// hold detection job only goes to a runner that names <c>detect-holds</c> (every version before it never does); the same holds
/// for <c>splat-prepare</c> and <c>splat-finish</c>, which no runner without them (null or any older list) ever sees.
/// </summary>
public static class RunnerCapabilities
{
    /// <summary>Trains photo-real views.</summary>
    public const string Splat = "splat";

    /// <summary>Renders wall textures (the wall-geometry package is importable and memory suffices).</summary>
    public const string Textures = "textures";

    /// <summary>Finds holds in capture photos (ONNX Runtime is importable on the runner).</summary>
    public const string DetectHolds = "detect-holds";

    /// <summary>Registers panel photos into a capture's cameras (COLMAP is on the runner).</summary>
    public const string RegisterPanels = "register-panels";

    /// <summary>Runs the splat worker's <c>splat-prepare</c> job (COLMAP is on the runner, and the memory suffices).</summary>
    public const string SplatPrepare = "splat-prepare";

    /// <summary>Runs the splat worker's <c>splat-finish</c> job (the finishing package imports on the runner).</summary>
    public const string SplatFinish = "splat-finish";

    /// <summary>
    /// Processes received iPhone scans (the scan pipeline is on the runner). Only an owned runner may claim a scan job, and
    /// only as the wall's own or the installation's fallback (<see cref="ScanRunnerRule"/>); the deployment's recognition
    /// runner never accepts it.
    /// </summary>
    public const string ProcessScan = "process-scan";

    /// <summary>
    /// Also takes scan jobs in create mode (a wall without a 3D model: the runner makes its first model from the scan). Not a
    /// kind of its own: a create job is a <see cref="ProcessScan"/> job, offered only to a runner that names both, so a runner
    /// from before create jobs never gets one.
    /// </summary>
    public const string ProcessScanCreate = "process-scan-create";

    /// <summary>The names a hello may list: the 3D kinds and the recognition kinds (runner protocol 1.2).</summary>
    private static readonly string[] Known =
        [Splat, Textures, DetectHolds, RegisterPanels, SplatPrepare, SplatFinish, ProcessScan, ProcessScanCreate, .. RecognitionKinds.All];

    /// <summary>
    /// The stored form of a hello's list: known names only (with <paramref name="recognitionOnly"/>, as for the instance
    /// runner, only the recognition kinds), de-duplicated, comma separated; null when none is left.
    /// </summary>
    public static string? Store(IEnumerable<string>? reported, bool recognitionOnly = false)
    {
        var allowed = recognitionOnly ? RecognitionKinds.All : Known;
        var names = (reported ?? []).Select(n => n?.Trim().ToLowerInvariant()).Where(n => n is not null && allowed.Contains(n)).Distinct().ToList();
        return names.Count == 0 ? null : string.Join(',', names);
    }

    /// <summary>Whether the stored list names a recognition kind (runner protocol 1.2).</summary>
    public static bool HasRecognition(string? stored) => RecognitionKinds.All.Any(k => Has(stored, k));

    /// <summary>The stored list as names (the hello answer's <c>capabilities</c>: what the server accepted).</summary>
    public static IReadOnlyList<string> Names(string? stored) => stored?.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? [];

    /// <summary>Whether a runner with this stored list may claim jobs of <paramref name="kind"/>.</summary>
    public static bool Allows(string? stored, GpuJobKind kind) => kind switch
    {
        GpuJobKind.Textures => Has(stored, Textures),
        GpuJobKind.DetectHolds => Has(stored, DetectHolds),
        GpuJobKind.RegisterPanels => Has(stored, RegisterPanels),
        GpuJobKind.SplatPrepare => Has(stored, SplatPrepare),
        GpuJobKind.SplatFinish => Has(stored, SplatFinish),
        GpuJobKind.ProcessScan => Has(stored, ProcessScan),
        _ => stored is null || Has(stored, Splat),
    };

    /// <summary>
    /// Whether a runner with this stored list may claim <paramref name="job"/>: its kind, and for a scan create job
    /// (<see cref="IsScanCreate"/>) also <see cref="ProcessScanCreate"/>.
    /// </summary>
    public static bool AllowsJob(string? stored, GpuJob job) =>
        Allows(stored, job.Kind) && (!IsScanCreate(job) || Has(stored, ProcessScanCreate));

    /// <summary>
    /// Whether <paramref name="job"/> is a scan job in create mode: it has no model to place (<see cref="GpuJob.GeometryModelId"/>
    /// is empty, as for a job without a model elsewhere).
    /// </summary>
    public static bool IsScanCreate(GpuJob job) => job.Kind == GpuJobKind.ProcessScan && job.GeometryModelId == Guid.Empty;

    /// <summary>Whether the stored list names <paramref name="capability"/>.</summary>
    public static bool Has(string? stored, string capability) =>
        stored is not null && stored.Split(',', StringSplitOptions.RemoveEmptyEntries).Contains(capability);

    /// <summary>The wire name of a job kind (the claim's <c>kind</c>).</summary>
    public static string KindName(GpuJobKind kind) => kind switch
    {
        GpuJobKind.Textures => Textures,
        GpuJobKind.DetectHolds => DetectHolds,
        GpuJobKind.RegisterPanels => RegisterPanels,
        GpuJobKind.SplatPrepare => SplatPrepare,
        GpuJobKind.SplatFinish => SplatFinish,
        GpuJobKind.ProcessScan => ProcessScan,
        _ => Splat,
    };
}
