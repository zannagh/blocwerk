// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Core.OwnRunners;

/// <summary>The last line before the server's own marker reader: refused for a wall that only uses its own runners.</summary>
public sealed class GuardedMarkerDetection(IMarkerDetectionService inner, OwnRunnersOnlyGate gate) : IMarkerDetectionService
{
    public Task<MarkerDetectionResult> DetectAsync(byte[] image, MarkerDetectionOptions? options, CancellationToken ct)
    {
        gate.EnsureServerMayInScope();
        return inner.DetectAsync(image, options, ct);
    }
}
