// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Shared.Refresh.Review;

namespace Blocwerk.Core.Tests;

public class SharedLoadTests
{
    [Fact]
    public async Task A_load_that_is_too_slow_times_out_and_a_retry_waits_for_the_same_load()
    {
        var load = new SharedLoad<string>();
        var answer = new TaskCompletionSource<string>();
        var started = 0;
        Task<string> Start()
        {
            started++;
            return answer.Task;
        }

        await Assert.ThrowsAsync<SharedLoadTimeoutException>(() => load.RunAsync(Start, TimeSpan.FromMilliseconds(20)));
        var retry = load.RunAsync(Start, TimeSpan.FromSeconds(5));
        answer.SetResult("review");

        Assert.Equal("review", await retry);
        Assert.Equal(1, started);
    }

    [Fact]
    public async Task A_late_answer_is_kept_for_the_retry()
    {
        var load = new SharedLoad<string>();
        var answer = new TaskCompletionSource<string>();
        await Assert.ThrowsAsync<SharedLoadTimeoutException>(() => load.RunAsync(() => answer.Task, TimeSpan.FromMilliseconds(20)));

        answer.SetResult("late");

        Assert.Equal("late", await load.RunAsync(() => throw new InvalidOperationException("started again"), TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task Without_a_timeout_it_waits_for_as_long_as_it_takes()
    {
        var load = new SharedLoad<string>();
        var answer = new TaskCompletionSource<string>();
        var waiting = load.RunAsync(() => answer.Task, timeout: null);
        await Task.Delay(50);

        Assert.False(waiting.IsCompleted);
        answer.SetResult("done");
        Assert.Equal("done", await waiting);
    }

    [Fact]
    public async Task A_failed_load_is_forgotten_so_the_retry_starts_a_new_one()
    {
        var load = new SharedLoad<string>();
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => load.RunAsync(() => Task.FromException<string>(new InvalidOperationException()), TimeSpan.FromSeconds(5)));

        Assert.Equal("second", await load.RunAsync(() => Task.FromResult("second"), TimeSpan.FromSeconds(5)));
    }
}
