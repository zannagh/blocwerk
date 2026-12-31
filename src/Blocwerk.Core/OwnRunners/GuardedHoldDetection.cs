// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Core.OwnRunners;

/// <summary>The last line before the server's own hold detector: refused for a wall that only uses its own runners.</summary>
public sealed class GuardedHoldDetection(IHoldDetectionService inner, OwnRunnersOnlyGate gate) : IHoldDetectionService
{
    public Task<List<DetectedHold>> DetectHoldsAsync(byte[] imageData, HoldDetectionParameters? parameters = null)
    {
        gate.EnsureServerMayInScope();
        return inner.DetectHoldsAsync(imageData, parameters);
    }
}
