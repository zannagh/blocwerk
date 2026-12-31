// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>A server detector that only counts how often it was asked.</summary>
internal sealed class CountingHoldDetection : IHoldDetectionService
{
    public int Calls { get; private set; }

    public Task<List<DetectedHold>> DetectHoldsAsync(byte[] imageData, HoldDetectionParameters? parameters = null)
    {
        Calls++;
        return Task.FromResult(new List<DetectedHold>());
    }
}
