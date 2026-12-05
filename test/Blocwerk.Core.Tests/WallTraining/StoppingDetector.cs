// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>A detector whose run is cut short by the app stopping: it cancels <paramref name="shutdown"/> and gives up.</summary>
internal sealed class StoppingDetector(CancellationTokenSource shutdown) : IHoldDetectionService
{
    public Task<List<DetectedHold>> DetectHoldsAsync(byte[] imageData, HoldDetectionParameters? parameters = null)
    {
        shutdown.Cancel();
        throw new OperationCanceledException(shutdown.Token);
    }
}
