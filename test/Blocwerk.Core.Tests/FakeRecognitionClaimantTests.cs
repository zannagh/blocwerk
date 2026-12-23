// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;

namespace Blocwerk.Core.Tests;

/// <summary>A test that waits in vain for a job says why, so a red run on a busy machine can be told from a fault.</summary>
public sealed class FakeRecognitionClaimantTests
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan Endless = TimeSpan.FromHours(1);

    [Fact]
    public async Task AWaitInVain_SaysWhichJobsThereAre_AndHowTheCallStands()
    {
        using var h = new WallTestHarness();
        using var f = await FakeRecognitionClaimant.FixtureAsync(h, RecognitionMode.Queue);

        var none = await WaitAsync(f, new TaskCompletionSource().Task, Short);
        Assert.StartsWith("0 of 2 recognition job(s) queued after", none);
        Assert.EndsWith("There are no jobs at all. The call that queues them was still running.", none);

        await f.EnqueueAsync(RecognitionLane.Interactive);
        var gone = await f.EnqueueAsync(RecognitionLane.Interactive);
        await f.Queue.CancelAsync(gone.Id, "nobody needs it", CancellationToken.None);

        // A call that has ended queues nothing more, so its wait does not use up the limit.
        var ended = await WaitAsync(f, Task.CompletedTask, Endless);
        Assert.StartsWith("1 of 2 recognition job(s) queued after", ended);
        Assert.Contains("All jobs: Queued, Cancelled (nobody needs it).", ended);
        Assert.EndsWith("had already ended (RanToCompletion).", ended);
        Assert.Contains("had failed: System.IO.IOException: disk full", await WaitAsync(f, Task.FromException(new IOException("disk full")), Endless));
    }

    private static async Task<string> WaitAsync(RecognitionFixture f, Task call, TimeSpan limit)
    {
        var wait = FakeRecognitionClaimant.QueuedAsync(f, 2, call, limit);
        Assert.Same(wait, await Task.WhenAny(wait, Task.Delay(TimeSpan.FromMinutes(1))));
        return (await Assert.ThrowsAsync<TimeoutException>(() => wait)).Message;
    }
}
