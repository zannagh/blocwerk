// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using NSubstitute;

namespace Blocwerk.Core.Tests.Refresh;

/// <summary>A wall update that reaches its review tells the wall's owner and admins, once.</summary>
public sealed class WallUpdateReadyNoticeTests
{
    [Fact]
    public async Task AnUpdateReadyToReview_SendsTheNoticeOnce()
    {
        using var h = new WallTestHarness();
        using var s = new RefreshScenario(h);
        await s.SeedMarkerWallWithEarlierCaptureAsync();
        var id = await s.DropPhotosAsync();

        await s.Service.SortAsync(id);
        await s.RunQueuedAsync();
        await s.Push.DidNotReceiveWithAnyArgs().NotifyWallUpdateReadyAsync(default);

        var sorted = await s.CurrentAsync();
        await s.Service.StartAsync(id, sorted.Picks.Select(p => new PanelChoice(p.Col, p.Row, p.PhotoId)).ToList());
        await s.RunQueuedAsync();

        var view = await s.CurrentAsync();
        Assert.True(view.Status == WallRefreshStatus.ReadyToApply, view.Error);
        await s.Push.Received(1).NotifyWallUpdateReadyAsync(h.WallId);
    }

    [Fact]
    public async Task AnUpdateSentBackToReview_ByTheReconfirm_DoesNotSendTheNoticeAgain()
    {
        using var h = new WallTestHarness();
        using var s = new RefreshScenario(h);
        s.Capture.Client.IsConfigured = false;
        var old = await s.SeedWallAsync();
        var view = await s.PrepareAsync();
        await WallUpdateSessionFixture.Sessions(h).SaveCarryDecisionAsync(h.WallId, new CarryoverDecision(old[0].Id, CarryKind.Removed, null));

        await s.Service.ApplyAsync(view.Id, view.Summary!.DecisionsVersion);
        await s.RunQueuedAsync();

        var back = await s.CurrentAsync();
        Assert.Equal(WallRefreshStatus.ReadyToApply, back.Status);
        Assert.Equal(WallRefreshProcessor.EditedSinceSummary, back.Error);
        await s.Push.Received(1).NotifyWallUpdateReadyAsync(h.WallId);
    }
}
