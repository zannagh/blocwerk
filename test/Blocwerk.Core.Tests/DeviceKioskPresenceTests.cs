// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.ApiAnswers;
using Blocwerk.Core.Tests.Gyms;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests;

/// <summary><c>/api/v1/walls/{w}/kiosk/me</c>: the app's user on a wall's kiosk tablet, and their PIN there.</summary>
public sealed class DeviceKioskPresenceTests
{
    [Fact]
    public async Task AMember_IsListedWithAPin_ChangesIt_AndLeavesTheTablet()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        h.ActingUser = member;

        Assert.Equal(new DeviceKioskPresence(false, false), await ReadAsync(h));
        Assert.IsType<NoContentResult>(await PutAsync(h, "1234"));
        Assert.Equal(new DeviceKioskPresence(true, true), await ReadAsync(h));
        Assert.IsType<NoContentResult>(await PutAsync(h, " 567890 "));

        Assert.False(await h.KioskService.VerifyPinAsync(h.WallId, member.Id, "1234"));
        Assert.True(await h.KioskService.VerifyPinAsync(h.WallId, member.Id, "567890"));
        Assert.Equal(member.Id, Assert.Single(await h.KioskService.GetConsentingUsersAsync(h.WallId)).UserId);

        Assert.IsType<NoContentResult>(await Controller(h).Delete(h.WallId, default));
        Assert.IsType<NoContentResult>(await Controller(h).Delete(h.WallId, default));
        Assert.Equal(new DeviceKioskPresence(false, false), await ReadAsync(h));
        Assert.Empty(await h.KioskService.GetConsentingUsersAsync(h.WallId));
    }

    [Fact]
    public async Task APinIsTakenAway_OnlyWhenTheAppSaysSo()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await PutAsync(h, "1234");

        Refused(400, DeviceKioskPresenceController.PinOrNoneMessage, await Controller(h).Put(h.WallId, null, default));
        Refused(400, DeviceKioskPresenceController.PinOrNoneMessage, await PutAsync(h, null));
        Refused(400, DeviceKioskPresenceController.PinOrNoneMessage, await PutAsync(h, " "));
        Refused(400, DeviceKioskPresenceController.PinOrNoneMessage, await PutAsync(h, "5678", withoutPin: true));
        foreach (var pin in new[] { "123", "123456789", "12a4", "\u0661\u0662\u0663\u0664", "\uFF11\uFF12\uFF13\uFF14" })
        {
            Refused(400, "A kiosk PIN must be 4 to 8 digits.", await PutAsync(h, pin));
        }

        Assert.True(await h.KioskService.VerifyPinAsync(h.WallId, h.Owner.Id, "1234"));

        Assert.IsType<NoContentResult>(await PutAsync(h, null, withoutPin: true));
        Assert.Equal(new DeviceKioskPresence(true, false), await ReadAsync(h));
    }

    [Fact]
    public async Task WhoIsNotOnTheMemberList_Gets404()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        h.ActingUser = await GymKit.AccountAsync(h, "stranger");

        Refused(404, DeviceKioskPresenceController.MembersOnlyMessage, await Controller(h).Get(h.WallId, default));
        Refused(404, DeviceKioskPresenceController.MembersOnlyMessage, await PutAsync(h, "1234"));
        Refused(404, DeviceKioskPresenceController.MembersOnlyMessage, await Controller(h).Delete(h.WallId, default));
        Assert.Empty(await h.KioskService.GetConsentingUsersAsync(h.WallId));
    }

    [Fact]
    public async Task OverHttp_EveryRoute_AnswersAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton<IKioskService>(h.KioskService));
        var path = $"/api/v1/walls/{h.WallId}/kiosk/me";

        await host.AnswersAsDescribedAsync("PUT", path, """{"pin":"1234"}""");
        await host.AnswersAsDescribedAsync("GET", path);
        Assert.Equal(new DeviceKioskPresence(true, true), await ReadAsync(h));
        await host.AnswersAsDescribedAsync("DELETE", path);

        Assert.Equal(new DeviceKioskPresence(false, false), await ReadAsync(h));
    }

    private static DeviceKioskPresenceController Controller(WallTestHarness h) => new(h.KioskService, h.DbContextFactory, h.CurrentUser);

    private static Task<IActionResult> PutAsync(WallTestHarness h, string? pin, bool withoutPin = false) =>
        Controller(h).Put(h.WallId, new DeviceKioskPresenceRequest { Pin = pin, WithoutPin = withoutPin }, default);

    private static async Task<DeviceKioskPresence> ReadAsync(WallTestHarness h) =>
        DeviceSectionBoulderKit.Ok<DeviceKioskPresence>(await Controller(h).Get(h.WallId, default));

    private static void Refused(int status, string message, IActionResult result) =>
        Assert.Equal((status, message), (DeviceSectionBoulderKit.Status(result), Assert.IsType<ApiErrorResponse>(((ObjectResult)result).Value).Message));
}
