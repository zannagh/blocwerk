// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Core.OwnRunners;

/// <summary>The last line before the server's own outlining: refused for a wall that only uses its own runners.</summary>
public sealed class GuardedHoldOutlineService(IHoldOutlineService inner, OwnRunnersOnlyGate gate) : IHoldOutlineService
{
    public IHoldOutlineSession OpenSession(byte[] encodedImage)
    {
        gate.EnsureServerMayInScope();
        return inner.OpenSession(encodedImage);
    }
}
