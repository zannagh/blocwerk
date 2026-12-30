// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Core.Tests.PullProposals;

/// <summary>A slot that is free some times and then stays taken.</summary>
internal sealed class BusyGate : IImageRecognitionGate
{
    public int Free { get; init; }

    public int Entered { get; private set; }

    public TaskCompletionSource Taken { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public bool Enabled => true;

    public async Task<T> RunAsync<T>(string operation, Func<Task<T>> work, CancellationToken ct = default)
    {
        if (++Entered > Free)
        {
            Taken.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
        }

        return await work();
    }

    public Task<IDisposable> EnterAsync(string operation, CancellationToken ct = default) => throw new NotSupportedException();

    public IDisposable Enter(string operation, CancellationToken ct = default) => throw new NotSupportedException();
}
