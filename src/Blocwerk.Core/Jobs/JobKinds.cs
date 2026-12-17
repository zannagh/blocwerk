// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Jobs;

/// <summary>The <see cref="JobProgressItem.Kind"/> values. Part of the API contract: never rename one.</summary>
public static class JobKinds
{
    /// <summary>A capture's pipeline (queued, detecting, solving, texturing, splatting).</summary>
    public const string Capture = "capture";

    /// <summary>A photo-real training on a 3D runner (queued, download, training, upload).</summary>
    public const string GpuTraining = "gpuTraining";

    /// <summary>A capture's wall textures rendered on a 3D runner (queued, download, rendering, upload); the job's <c>gpuJobId</c> names it.</summary>
    public const string GpuTextures = "gpuTextures";

    /// <summary>
    /// The holds of a capture's photos found on a 3D runner for the hold proposal search (queued, download, detecting, upload);
    /// the job's <c>gpuJobId</c> names it.
    /// </summary>
    public const string GpuHolds = "gpuHolds";

    /// <summary>An iPhone scan processed into a wall update on the wall's 3D runner (queued, download, processing, upload).</summary>
    public const string GpuScan = "gpuScan";

    /// <summary>The server finishing a trained view (crop, export, LOD) and installing it.</summary>
    public const string Finish = "finish";

    /// <summary>One step of a capture's follow-up chain.</summary>
    public const string FollowUp = "followUp";

    /// <summary>A finished capture's wall textures rendered again.</summary>
    public const string TextureRerender = "textureRerender";

    /// <summary>A finished capture's 3D model solved again.</summary>
    public const string Resolve = "resolve";

    /// <summary>A capture package being imported (replayed) from another instance.</summary>
    public const string Import = "import";

    /// <summary>A wall admin's "Find holds from all photos" search (queued, then one photo after the other).</summary>
    public const string HoldSearch = "holdSearch";

    /// <summary>
    /// The photos of a wall searched for holds (one item per batch of photos: <c>step</c> of <c>totalSteps</c> photos done),
    /// read from the recognition jobs. Its <c>gpuJobId</c> is not set.
    /// </summary>
    public const string HoldDetection = "holdDetection";

    /// <summary>The outlines of a wall's holds traced on its photos (one item per batch of photos, like <see cref="HoldDetection"/>).</summary>
    public const string HoldOutline = "holdOutline";

    /// <summary>Whether the kind is a job on a 3D runner (<see cref="GpuTraining"/>, <see cref="GpuTextures"/> or <see cref="GpuHolds"/>).</summary>
    public static bool IsGpu(string kind) => kind is GpuTraining or GpuTextures or GpuHolds;

    /// <summary>Every kind, in display order.</summary>
    public static IReadOnlyList<string> All { get; } =
        [Capture, GpuTraining, GpuTextures, GpuHolds, Finish, FollowUp, TextureRerender, Resolve, Import, HoldSearch, HoldDetection, HoldOutline];
}

/// <summary>The <see cref="JobProgressItem.State"/> values. Part of the API contract: never rename one.</summary>
public static class JobStates
{
    public const string Queued = "queued";

    public const string Running = "running";

    public const string Succeeded = "succeeded";

    /// <summary>Ended without doing anything (a follow-up step with nothing to do).</summary>
    public const string Skipped = "skipped";

    public const string Failed = "failed";

    public const string Cancelled = "cancelled";

    /// <summary>Whether the job is still to end.</summary>
    public static bool IsActive(string state) => state is Queued or Running;
}

/// <summary>The <see cref="JobProgressItem.EtaSource"/> values.</summary>
public static class JobEtaSources
{
    /// <summary>From the job's own rate (steps or bytes per second since the current claim started).</summary>
    public const string Rate = "rate";

    /// <summary>From the median duration of the same stage in recent jobs.</summary>
    public const string History = "history";
}
