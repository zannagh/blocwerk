// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests;

/// <summary>W1b: concurrent misses of one rendition share one load, and renders queue at the process-wide limit.</summary>
public class RenditionFlightsTests
{
    private static readonly TimeSpan HangGuard = TimeSpan.FromSeconds(60);

    [Fact]
    public async Task ConcurrentMisses_ShareOneLoad()
    {
        var flights = new RenditionFlights();
        var gate = new TaskCompletionSource();
        var loads = 0;
        var misses = Enumerable.Range(0, 5).Select(_ => flights.RunAsync("k", async () =>
        {
            Interlocked.Increment(ref loads);
            await gate.Task;
            return new ImageVariant([1], "image/jpeg", IsOriginal: false);
        }, CancellationToken.None)).ToList();

        gate.SetResult();
        await Task.WhenAll(misses);

        Assert.Equal(1, loads);
    }

    [Fact]
    public async Task Renders_StayWithinTheLimit_AndTheRestQueue()
    {
        var flights = new RenditionFlights();
        using var release = new ManualResetEventSlim();

        // Each holder renders on a thread of its own, so filling the limit never waits for the thread pool.
        var holders = Enumerable.Range(0, RenditionFlights.RenderConcurrency).Select(_ => Hold(flights, release)).ToList();
        var started = 0;
        List<Task<int>> queued;
        try
        {
            await Task.WhenAll(holders.Select(h => h.Entered)).WaitAsync(HangGuard);

            // A free slot is taken and rendered on the calling thread before RenderAsync returns, so these queued.
            queued = Enumerable.Range(0, 4)
                .Select(_ => flights.RenderAsync(() => Interlocked.Increment(ref started), CancellationToken.None))
                .ToList();

            Assert.Equal(0, Volatile.Read(ref started));
            Assert.DoesNotContain(queued, q => q.IsCompleted);
        }
        finally
        {
            release.Set();
        }

        await Task.WhenAll(holders.Select(h => h.Done).Concat(queued)).WaitAsync(HangGuard);
        Assert.Equal(4, started);
    }

    private static (Task Entered, Task<int> Done) Hold(RenditionFlights flights, ManualResetEventSlim release)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var done = Task.Factory.StartNew(
            () => flights.RenderAsync(
                () =>
                {
                    entered.SetResult();
                    release.Wait(HangGuard);
                    return 0;
                },
                CancellationToken.None),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default).Unwrap();
        return (entered.Task, done);
    }
}
