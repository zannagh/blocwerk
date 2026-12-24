// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Enums;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;

using static Blocwerk.Core.Tests.RedetectControllerKit;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>GET /api/v1/walls/{w}/panels/{p}/redetect</c>: whether the installation has re-detect switched on, for the hold
/// editors only, with the refusals of the other re-detect routes. Asking starts nothing.
/// </summary>
public sealed class DevicePanelRedetectAvailableTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData(null, false)]
    [InlineData(WallRole.Admin, true)]
    [InlineData(WallRole.Moderator, true)]
    public async Task AHoldEditor_IsToldTheInstallationsSwitch(WallRole? role, bool enabled)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        if (role is { } r)
        {
            f.Harness.ActingUser = await f.Harness.AddMemberAsync($"{r}@test", r);
        }

        var planner = new ControlledRedetectPlanner();
        var answer = await AskAsync(f, planner, enabled);

        Assert.Equal(enabled, Value<DeviceRedetectAvailableResponse>(answer, 200).Available);
        Assert.Empty(planner.Runs);
    }

    [Fact]
    public void AnInstallationThatSaysNothing_HasItSwitchedOff() =>
        Assert.False(new BlocwerkSettings().HoldDetection.RedetectEnabled);

    [Theory]
    [InlineData(WallRole.Member)]
    [InlineData(WallRole.Guest)]
    public async Task AMemberWhoIsNoEditor_Gets403(WallRole role)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        f.Harness.ActingUser = await f.Harness.AddMemberAsync($"{role}@test", role);

        Refused(await AskAsync(f, new ControlledRedetectPlanner(), true), 403, DevicePanelRedetectController.EditorsOnly);
    }

    [Fact]
    public async Task AnotherAccount_AnUnknownWall_AndAnotherWallsPanel_Get404()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var planner = new ControlledRedetectPlanner();

        Refused(await AskAsync(f, planner, true, panelId: Guid.NewGuid()), 404, DevicePanelRedetectController.PanelGone);
        Assert.IsType<NotFoundResult>(await AskAsync(f, planner, true, wallId: Guid.NewGuid()));
        f.Harness.ActingUser = await OutsiderAsync(f.Harness);
        Assert.IsType<NotFoundResult>(await AskAsync(f, planner, true));
    }

    private static Task<IActionResult> AskAsync(
        PanelCropFixture f, ControlledRedetectPlanner planner, bool enabled, Guid? wallId = null, Guid? panelId = null)
    {
        var settings = new BlocwerkSettings();
        settings.HoldDetection.RedetectEnabled = enabled;
        var (store, runner) = Fake(planner);
        return Controller(f, store, runner, settings).Available(wallId ?? f.Harness.WallId, panelId ?? f.PanelId, default);
    }
}
