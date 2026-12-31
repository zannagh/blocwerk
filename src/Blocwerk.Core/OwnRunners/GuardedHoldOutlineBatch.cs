// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Core.OwnRunners;

/// <summary>The last line before the server's own outline tracer: refused for a wall that only uses its own runners.</summary>
public sealed class GuardedHoldOutlineBatch(IHoldOutlineBatch inner, OwnRunnersOnlyGate gate) : IHoldOutlineBatch
{
    public Task<HoldOutlineBatchResult> OutlineAsync(
        byte[] photo, IReadOnlyList<HoldSeed> seeds, HoldOutlineBatchOptions options, CancellationToken ct = default)
    {
        gate.EnsureServerMayInScope();
        return inner.OutlineAsync(photo, seeds, options, ct);
    }
}
