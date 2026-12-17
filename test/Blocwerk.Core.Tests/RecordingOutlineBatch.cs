// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>The in-app outline batch of a test: records each call's seeds and how many ran at the same time.</summary>
internal sealed class RecordingOutlineBatch(IHoldOutlineBatch inner) : IHoldOutlineBatch
{
    private int running;
    private int maxConcurrent;

    public List<IReadOnlyList<HoldSeed>> Calls { get; } = [];

    public int MaxConcurrent => maxConcurrent;

    public async Task<HoldOutlineBatchResult> OutlineAsync(
        byte[] photo, IReadOnlyList<HoldSeed> seeds, HoldOutlineBatchOptions options, CancellationToken ct = default)
    {
        lock (Calls)
        {
            Calls.Add(seeds);
        }

        var now = Interlocked.Increment(ref running);
        int seen;
        while ((seen = Volatile.Read(ref maxConcurrent)) < now && Interlocked.CompareExchange(ref maxConcurrent, now, seen) != seen)
        {
        }

        try
        {
            await Task.Delay(50, ct);
            return await inner.OutlineAsync(photo, seeds, options, ct);
        }
        finally
        {
            Interlocked.Decrement(ref running);
        }
    }
}
