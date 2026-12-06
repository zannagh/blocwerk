// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.ScanCarry;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Tests.ScanCarry;

/// <summary>A link the same-spot rule made goes through the scan check like the matcher's pairs.</summary>
public class ScanSameSpotFlowTests
{
    [Fact]
    public async Task ASameSpotLink_GoesThroughTheScanCheck_AndAClearSizeChangeIsAsked()
    {
        using var h = new WallTestHarness();

        // The matcher misses hold 2, whose spot still looks like it (0.85). The new photo shows a hold four times its size there:
        // not inside the old hold, so the triage keeps it, and the same-spot rule links the two.
        var w = await ScanUpdateWall.SeedAsync(h, new MissingHoldMatcher(ScanUpdateWall.X(2), ScanUpdateWall.Y(2)), probe: new ScriptedPresenceProbe { Default = 0.85 });
        w.Detections(Enumerable.Range(0, 11).Select(i => (ScanUpdateWall.X(i), ScanUpdateWall.Y(i), i == 2 ? 0.03 : 0.0075)));
        await w.StageAsync();

        var session = await w.Service.ResumeAsync(w.WallId);

        // The rule's link (its confidence is the spot score, 0.85; the matcher's are 0.9) was asked about its size, and taken
        // apart like any asked pair: the old hold is no longer linked, nor left as an unpaired hold.
        var asked = Assert.Single(session.ScanProposals!, p => p.OldId == w.Old[2]);
        Assert.Equal((ScanReason.Size, 0.85), (asked.Reason, asked.Confidence));
        Assert.DoesNotContain(session.Carryover, p => p.OldHoldId == w.Old[2]);
        Assert.DoesNotContain(w.Old[2], session.RemovedCandidateHoldIds);
    }

    /// <summary>Pairs like <see cref="SameFrameHoldMatcher"/>, except the old hold at one spot, which it leaves unpaired.</summary>
    private sealed class MissingHoldMatcher(double x, double y) : IHoldOverlapMatcher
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
            var all = new SameFrameHoldMatcher().Match(leftImage, leftHolds, rightImage, rightHolds, direction, diag, seed);
            var missed = leftHolds.Where(l => Math.Abs(l.X - x) < 0.01 && Math.Abs(l.Y - y) < 0.01).Select(l => l.Id).ToHashSet();
            var dropped = all.Proposals.Where(p => missed.Contains(p.LeftHoldId)).ToList();
            return all with
            {
                Proposals = all.Proposals.Except(dropped).ToList(),
                UnmatchedLeft = [.. all.UnmatchedLeft, .. dropped.Select(p => p.LeftHoldId)],
                UnmatchedRight = [.. all.UnmatchedRight, .. dropped.Select(p => p.RightHoldId)],
            };
        }
    }
}
