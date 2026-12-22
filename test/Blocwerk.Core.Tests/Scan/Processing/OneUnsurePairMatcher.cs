// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>Pairs like <see cref="PositionHoldMatcher"/>, but is not sure about the first pair.</summary>
internal sealed class OneUnsurePairMatcher : IHoldOverlapMatcher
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
        var all = new PositionHoldMatcher().Match(leftImage, leftHolds, rightImage, rightHolds, direction, diag, seed);
        return all with { Proposals = [.. all.Proposals.Select((p, i) => i == 0 ? p with { Confidence = 0.6 } : p)] };
    }
}
