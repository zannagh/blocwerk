// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared.Refresh.Review;

/// <summary>
/// One load at a time that a caller may stop waiting for. A load that is still running when the next call comes is
/// waited for again, not started a second time, so Retry never stacks requests, and its late answer is not lost.
/// </summary>
/// <typeparam name="T">What is loaded.</typeparam>
internal sealed class SharedLoad<T>
{
    private Task<T>? inFlight;

    /// <summary>
    /// Waits for the load, starting it when none is running. Throws <see cref="SharedLoadTimeoutException"/> when it is not
    /// done within <paramref name="timeout"/> (never when that is null); the load itself goes on.
    /// </summary>
    /// <param name="start">Starts the load.</param>
    /// <param name="timeout">How long to wait, or null to wait for as long as it takes.</param>
    /// <returns>What the load answered.</returns>
    public async Task<T> RunAsync(Func<Task<T>> start, TimeSpan? timeout)
    {
        var task = inFlight ??= Observed(start());
        try
        {
            return timeout is { } limit ? await task.WaitAsync(limit) : await task;
        }
        catch (TimeoutException) when (!task.IsCompleted)
        {
            // Our own wait ran out; a TimeoutException the load itself failed with is left as it is.
            throw new SharedLoadTimeoutException();
        }
        finally
        {
            if (task.IsCompleted && ReferenceEquals(inFlight, task))
            {
                inFlight = null;
            }
        }
    }

    // A load nobody waits for any more must not leave an unobserved failure behind.
    private static Task<T> Observed(Task<T> task)
    {
        _ = task.ContinueWith(t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        return task;
    }
}
