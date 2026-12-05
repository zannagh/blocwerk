// <copyright file="RefreshSessionOwnershipTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Blocwerk.Core.Refresh;

namespace Blocwerk.Core.Tests.Refresh;

/// <summary>
/// An open session an "Update wall" run staged and owns is that run's work, so the wall page never offers it as a
/// step-by-step update to continue, finish or discard; any other open session it does.
/// </summary>
public class RefreshSessionOwnershipTests
{
    private static readonly Guid Session = Guid.NewGuid();

    [Theory]
    [InlineData(WallRefreshStatus.Running)]
    [InlineData(WallRefreshStatus.ReadyToApply)]
    [InlineData(WallRefreshStatus.Applying)]
    public void AnOpenRunThatRecordedTheSession_OwnsIt(WallRefreshStatus status)
    {
        Assert.True(RefreshSessionOwnership.Owns(Run(status, Session), Session));
    }

    [Theory]
    [InlineData(WallRefreshStatus.Done)]
    [InlineData(WallRefreshStatus.Failed)]
    [InlineData(WallRefreshStatus.Discarded)]
    public void AFinishedRun_OwnsNothing_SoTheStepByStepUpdateCanBeContinued(WallRefreshStatus status)
    {
        Assert.False(RefreshSessionOwnership.Owns(Run(status, Session), Session));
    }

    [Fact]
    public void ARunOfAnotherSession_OrNoRunAtAll_DoesNotOwnIt()
    {
        Assert.False(RefreshSessionOwnership.Owns(Run(WallRefreshStatus.Running, Guid.NewGuid()), Session));
        Assert.False(RefreshSessionOwnership.Owns(Run(WallRefreshStatus.Running, null), Session));
        Assert.False(RefreshSessionOwnership.Owns(null, Session));
    }

    private static WallRefreshView Run(WallRefreshStatus status, Guid? sessionId) =>
        new(Guid.NewGuid(), Guid.NewGuid(), status, [], [], [], [], null, null, false, null, DateTimeOffset.UtcNow, UpdateSessionId: sessionId);
}
