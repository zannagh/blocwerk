// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>Lets only a few files be taken apart at a time, off the caller's thread.</summary>
internal sealed class GlbRewriteGate(int slots, TimeSpan wait)
{
    private readonly SemaphoreSlim free = new(slots, slots);

    /// <summary>The gate of the process.</summary>
    public static GlbRewriteGate Shared { get; } = new(2, TimeSpan.FromSeconds(5));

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
