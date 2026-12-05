// <copyright file="StepByStepUpdateProbeTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Pages.Walls;

namespace Blocwerk.Core.Tests.Refresh;

/// <summary>
/// When the wall page offers an open session as a step-by-step update: never on a wall tablet (the run is not even read
/// there, the refresh service refuses a kiosk), never when a run owns it, and a run that cannot be read only stops the
/// offer: it never throws, so the page keeps the open session and its "an update is in progress" notice.
/// </summary>
public class StepByStepUpdateProbeTests
{
    private static readonly Guid Session = Guid.NewGuid();

    [Fact]
    public async Task OnAWallTablet_TheRunIsNotRead_AndNothingIsOffered()
    {
        var read = false;

        var offered = await StepByStepUpdateProbe.IsStepByStepAsync(Session, kiosk: true, () => { read = true; return Task.FromResult<WallRefreshView?>(null); });

        Assert.False(offered);
        Assert.False(read);
    }

    [Fact]
    public async Task ARunThatCannotBeRead_StopsTheOffer_WithoutThrowing()
    {
        Exception? told = null;

        var offered = await StepByStepUpdateProbe.IsStepByStepAsync(
            Session, kiosk: false, () => throw new KioskRestrictedException("Reading the update"), ex => told = ex);

        Assert.False(offered);
        Assert.IsType<KioskRestrictedException>(told);
    }

    [Fact]
    public async Task ASessionNoRunOwns_IsOffered_AndARunsOwnSessionIsNot()
    {
        Assert.True(await StepByStepUpdateProbe.IsStepByStepAsync(Session, kiosk: false, () => Task.FromResult<WallRefreshView?>(null)));
        Assert.False(await StepByStepUpdateProbe.IsStepByStepAsync(Session, kiosk: false, () => Task.FromResult<WallRefreshView?>(Run(Session))));
        Assert.False(await StepByStepUpdateProbe.IsStepByStepAsync(null, kiosk: false, () => Task.FromResult<WallRefreshView?>(null)));
    }

    private static WallRefreshView Run(Guid sessionId) =>
        new(Guid.NewGuid(), Guid.NewGuid(), WallRefreshStatus.Running, [], [], [], [], null, null, false, null, DateTimeOffset.UtcNow, UpdateSessionId: sessionId);
}
