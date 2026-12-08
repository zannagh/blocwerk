// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Runners;

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>The one rule for who processes a wall's scan: its own runner first, the installation's as fallback, nobody else.</summary>
public class ScanRunnerRuleTests
{
    [Theory]
    [InlineData(true, false, false, ScanRunnerRole.Own)]
    [InlineData(true, true, true, ScanRunnerRole.Own)]
    [InlineData(false, true, true, ScanRunnerRole.Fallback)]
    [InlineData(false, true, false, ScanRunnerRole.None)]
    [InlineData(false, false, true, ScanRunnerRole.None)]
    [InlineData(false, false, false, ScanRunnerRole.None)]
    public void TheRole_FollowsAssignmentAndWhoSharedIt(bool assigned, bool shared, bool ownerIsSiteAdmin, ScanRunnerRole role) =>
        Assert.Equal(role, ScanRunnerRule.RoleOf(assigned, shared, ownerIsSiteAdmin));

    [Theory]
    [InlineData(ScanRunnerRole.Own, true, true)]
    [InlineData(ScanRunnerRole.Own, false, true)]
    [InlineData(ScanRunnerRole.Fallback, true, false)]
    [InlineData(ScanRunnerRole.Fallback, false, true)]
    [InlineData(ScanRunnerRole.None, false, false)]
    [InlineData(ScanRunnerRole.None, true, false)]
    public void TheFallback_ClaimsOnlyWhenNoOwnRunnerIsAvailable(ScanRunnerRole role, bool ownAvailable, bool mayClaim)
    {
        Assert.Equal(mayClaim, ScanRunnerRule.MayClaim(role, ownAvailable));
        Assert.Equal(role != ScanRunnerRole.None, ScanRunnerRule.MayHold(role));
    }
}
