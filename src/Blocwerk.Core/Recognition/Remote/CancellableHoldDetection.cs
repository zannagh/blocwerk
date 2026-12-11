// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Core.Recognition.Remote;

/// <summary>
/// Hold detection that a caller can give up. <see cref="IHoldDetectionService"/> takes no token, so the token is
/// honoured around it: a queued job is cancelled, a wait for a recognition slot ends, and a detection that has not
/// started never starts. One already inside the model runs to its end (it cannot be interrupted) and its result is
/// thrown away.
/// </summary>
public static class CancellableHoldDetection
{
    /// <summary>Detects the holds on <paramref name="photo"/>, on the thread pool: the detector blocks its thread for seconds.</summary>
    /// <param name="detector">The detector, queued or in-process.</param>
    /// <param name="photo">The photo.</param>
    /// <param name="gate">The recognition gate the in-process detector runs behind; waited for here, with the token.</param>
    /// <param name="ct">Gives the detection up.</param>
    /// <returns>The detected holds.</returns>
    public static async Task<List<DetectedHold>> DetectHoldsAsync(
        this IHoldDetectionService detector, byte[] photo, IImageRecognitionGate? gate, CancellationToken ct)
    {
        var queued = detector as QueuedHoldDetectionService;
        if (queued is not null && await Task.Run(() => queued.DetectRemoteAsync(photo, ct), ct) is { } remote)
        {
            return remote;
        }

        Task<List<DetectedHold>> InAppAsync()
        {
            ct.ThrowIfCancellationRequested();
            return queued is not null ? queued.DetectInAppAsync(photo) : detector.DetectHoldsAsync(photo);
        }

        // The detector's own wait for this slot takes no token; with the slot held here it nests and does not wait again.
        // Switched off, the detector answers without a slot, and asking the gate for one would fail.
        var found = gate is { Enabled: true }
            ? await gate.RunAsync("detect", () => Task.Run(InAppAsync, ct), ct)
            : await Task.Run(InAppAsync, ct);
        ct.ThrowIfCancellationRequested();
        return found;
    }
}
