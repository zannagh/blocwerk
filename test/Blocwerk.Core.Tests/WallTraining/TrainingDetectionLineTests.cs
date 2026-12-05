// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>The order the waiting photos are detected in.</summary>
public sealed class TrainingDetectionLineTests
{
    [Fact]
    public async Task Owners_TakeTurns_AndAPhotoQueuedTwiceRunsOnce()
    {
        var (anna, ben) = (Guid.NewGuid(), Guid.NewGuid());
        var (a1, a2, a3, b1) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var line = new TrainingDetectionLine();
        line.Add(a1, anna);
        line.Add(a2, anna);
        line.Add(a2, anna);
        line.Add(a3, anna);
        line.Add(b1, ben);

        var order = new List<Guid>();
        for (var i = 0; i < 4; i++)
        {
            order.Add(await line.TakeAsync(CancellationToken.None));
        }

        Assert.Equal([a1, b1, a2, a3], order);
        using var none = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => line.TakeAsync(none.Token));
    }
}
