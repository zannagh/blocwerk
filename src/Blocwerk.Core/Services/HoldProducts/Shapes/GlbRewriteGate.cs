// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>Lets only a few files be taken apart at a time, off the caller's thread.</summary>
internal sealed class GlbRewriteGate(int slots, TimeSpan wait)
{
    private readonly SemaphoreSlim free = new(slots, slots);

    /// <summary>The gate of the process.</summary>
    public static GlbRewriteGate Shared { get; } = new(2, TimeSpan.FromSeconds(5));

    /// <summary>
    /// Compares two shapes in a slot of the gate, within <paramref name="limit"/>: too slow is "not the same".
    /// </summary>
    public async Task<bool> CompareAsync(Func<CancellationToken, bool> same, TimeSpan limit, CancellationToken ct)
    {
        if (!await free.WaitAsync(wait, ct))
        {
            throw new HoldModelBusyException("Other models are being read right now. Try again in a moment.");
        }

        try
        {
            using var limited = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limited.CancelAfter(limit);
            return await Task.Run(() => same(limited.Token), limited.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return false;
        }
        finally
        {
            free.Release();
        }
    }

    public async Task<byte[]> RewriteAsync(byte[] glb, CancellationToken ct)
    {
        if (!await free.WaitAsync(wait, ct))
        {
            throw new HoldModelBusyException("Other models are being read right now. Try again in a moment.");
        }

        try
        {
            return await Task.Run(() => GlbRewriter.Rewrite(glb, ct), ct);
        }
        finally
        {
            free.Release();
        }
    }
}
