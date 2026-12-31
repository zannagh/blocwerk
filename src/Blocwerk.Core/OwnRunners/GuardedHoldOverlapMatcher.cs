// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.Extensions.Logging;
using Blocwerk.Core.Abstractions;

namespace Blocwerk.Core.OwnRunners;

/// <summary>The last line before the server's own photo matching: refused for a wall that only uses its own runners.</summary>
public sealed class GuardedHoldOverlapMatcher(IHoldOverlapMatcher inner, OwnRunnersOnlyGate gate) : IHoldOverlapMatcher, IHoldCarryMatcher
{
    public HoldOverlapResult Match(
        byte[] leftImage,
        IReadOnlyList<MatcherHold> leftHolds,
        byte[] rightImage,
        IReadOnlyList<MatcherHold> rightHolds,
        HoldOverlapDirection direction,
        ILogger? diag = null,
        HoldOverlapSeed? seed = null)
    {
        gate.EnsureServerMayInScope();
        return inner.Match(leftImage, leftHolds, rightImage, rightHolds, direction, diag, seed);
    }

    public HoldOverlapResult MatchCarry(
        byte[] leftImage,
        IReadOnlyList<MatcherHold> leftHolds,
        byte[] rightImage,
        IReadOnlyList<MatcherHold> rightHolds,
        HoldOverlapDirection direction,
        ILogger? diag = null,
        HoldOverlapSeed? seed = null)
    {
        gate.EnsureServerMayInScope();
        return inner is IHoldCarryMatcher carry
            ? carry.MatchCarry(leftImage, leftHolds, rightImage, rightHolds, direction, diag, seed)
            : inner.Match(leftImage, leftHolds, rightImage, rightHolds, direction, diag, seed);
    }
}
