// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Entities;

/// <summary>What a <see cref="GpuJob"/> asks a 3D runner to do. Stored as its integer value; never renumber.</summary>
public enum GpuJobKind
{
    /// <summary>Train the capture's photo-real view (a Gaussian splat).</summary>
    Splat = 0,

    /// <summary>
    /// Render the capture's wall textures (the wall-geometry renderer) on a machine with more memory than the server has.
    /// Only runners that advertise the <c>textures</c> capability get it.
    /// </summary>
    Textures = 1,

    /// <summary>
    /// Find the holds in a capture's photos for the hold proposal search (the app's model and tiling, run on the runner).
    /// Only runners that advertise the <c>detect-holds</c> capability get it; without one the app detects them itself.
    /// </summary>
    DetectHolds = 2,

    /// <summary>
    /// Register a wall's panel photos into its capture's solved cameras (COLMAP on the runner), so their holds can be placed
    /// on the photo-real surface. Only runners that advertise the <c>register-panels</c> capability get it.
    /// </summary>
    RegisterPanels = 3,

    /// <summary>
    /// The CPU half before the training (photos to training bundle, or the markerless reconstruction), run by a 3D runner so the
    /// server needs no splat worker. The input and result are runner envelopes (<c>RunnerComputeEnvelope</c>). Only runners that
    /// advertise <c>splat-prepare</c> and have the memory get it.
    /// </summary>
    SplatPrepare = 4,

    /// <summary>
    /// The CPU half after the training (the trained scene to the files the app installs), run by a 3D runner. Only runners that
    /// advertise <c>splat-finish</c> and have the memory get it.
    /// </summary>
    SplatFinish = 5,

    /// <summary>
    /// Process a received iPhone scan into a wall update (the scan pipeline on the owner's machine). Only runners owned by an
    /// admin of the wall and assigned to it that advertise <c>process-scan</c> get it; shared runners never do. The bundle
    /// is <c>job.json</c> and the wall's model (<c>docs/scan-processing.md</c>); <see cref="GpuJob.CaptureId"/> is the scan.
    /// </summary>
    ProcessScan = 6,
}
