// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Core.OwnRunners;

/// <summary>The last line before the server's own presence check: refused for a wall that only uses its own runners.</summary>
public sealed class GuardedHoldPresenceProbe(IHoldPresenceProbe inner, OwnRunnersOnlyGate gate) : IHoldPresenceProbe
{
    public IReadOnlyList<double?> Score(byte[] oldImage, byte[] newImage, IReadOnlyList<PresenceQuery> queries)
    {
        gate.EnsureServerMayInScope();
        return inner.Score(oldImage, newImage, queries);
    }
}
