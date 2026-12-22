// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>POST /api/v1/walls/{w}/kiosk/pairings</c>: the wall settings' "Register a tablet" for the companion app. Admins
/// approve the code for the wall in the route (the wall gets its own kiosk key); members and guests 403, other accounts
/// 404; a code that cannot be used is one 404 and counts as a guess, and too many guesses are 429.
/// </summary>
public sealed class DeviceKioskPairingControllerTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(WallRole.Admin)]
    public async Task TheOwnerOrAnAdmin_ApprovesTheTablet_ForThisWall(WallRole? role)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        if (role is { } r)
        {
            h.ActingUser = await h.AddMemberAsync("admin@test", r);
        }

        var registry = new KioskPairingRegistry();
        var entry = registry.Create()!;

        Assert.IsType<NoContentResult>(await Controller(h, registry).Approve(h.WallId, new DeviceKioskPairingRequest { Code = $" {entry.Code} " }, default));
        Assert.Equal(KioskPairingStatus.Approved, registry.Find(entry.Id)!.Status);
        Assert.Single(await h.ApiKeyService.GetWallKeysAsync(h.WallId, h.Owner.Id), k => k.Scope == ApiKeyScope.Kiosk);
    }

    [Theory]
    [InlineData(WallRole.Member)]
    [InlineData(WallRole.Moderator)]
    [InlineData(WallRole.Guest)]
    public async Task AMemberWithoutTheRole_Gets403_AndTheTabletKeepsWaiting(WallRole role)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        h.ActingUser = await h.AddMemberAsync($"{role}@test", role);
        var registry = new KioskPairingRegistry();
        var entry = registry.Create()!;

        Refused(await Controller(h, registry).Approve(h.WallId, new DeviceKioskPairingRequest { Code = entry.Code }, default), 403);
        Assert.Equal(KioskPairingStatus.Pending, registry.Find(entry.Id)!.Status);
    }

    [Fact]
    public async Task AnotherAccount_AndAnUnknownWall_Get404()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var registry = new KioskPairingRegistry();
        var entry = registry.Create()!;
        var unknown = await Controller(h, registry).Approve(Guid.NewGuid(), new DeviceKioskPairingRequest { Code = entry.Code }, default);
        h.ActingUser = await OutsiderAsync(h);

        Assert.IsType<NotFoundResult>(unknown);
        Assert.IsType<NotFoundResult>(await Controller(h, registry).Approve(h.WallId, new DeviceKioskPairingRequest { Code = entry.Code }, default));
        Assert.Equal(KioskPairingStatus.Pending, registry.Find(entry.Id)!.Status);
    }

    [Fact]
    public async Task AnUnusableCode_IsOne404_AndGuessesAreThrottled()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var registry = new KioskPairingRegistry();
        var throttle = new KioskThrottleRegistry();
        var controller = Controller(h, registry, throttle);

        Refused(await controller.Approve(h.WallId, new DeviceKioskPairingRequest(), default), 400);
        for (var i = 0; i < KioskThrottleRegistry.MaxAttempts; i++)
        {
            Refused(
                await controller.Approve(h.WallId, new DeviceKioskPairingRequest { Code = "000000" }, default),
                404,
                DeviceKioskPairingController.UnavailableMessage);
        }

        var entry = registry.Create()!;
        Refused(
            await controller.Approve(h.WallId, new DeviceKioskPairingRequest { Code = entry.Code }, default),
            429,
            DeviceKioskPairingController.ThrottledMessage);
        Assert.Equal(KioskPairingStatus.Pending, registry.Find(entry.Id)!.Status);
    }

    [Fact]
    public async Task AnApprovedCode_CannotBeApprovedAgain()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var registry = new KioskPairingRegistry();
        var entry = registry.Create()!;
        var controller = Controller(h, registry);

        Assert.IsType<NoContentResult>(await controller.Approve(h.WallId, new DeviceKioskPairingRequest { Code = entry.Code }, default));
        Refused(await controller.Approve(h.WallId, new DeviceKioskPairingRequest { Code = entry.Code }, default), 404);
        Assert.Single(await h.ApiKeyService.GetWallKeysAsync(h.WallId, h.Owner.Id), k => k.Scope == ApiKeyScope.Kiosk);
    }

    private static void Refused(IActionResult result, int status, string? message = null)
    {
        var refused = Assert.IsType<ObjectResult>(result);
        Assert.Equal(status, refused.StatusCode);
        var error = Assert.IsType<ApiErrorResponse>(refused.Value);
        if (message is not null)
        {
            Assert.Equal(message, error.Message);
        }
    }

    private static async Task<User> OutsiderAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var user = new User { Identifier = "outsider@test", DisplayName = "Outsider" };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private static DeviceKioskPairingController Controller(
        WallTestHarness h, KioskPairingRegistry registry, KioskThrottleRegistry? throttle = null) =>
        new(
            new KioskPairingApprover(h.ApiKeyService, h.CurrentUser, h.WallService, registry, NullLogger<KioskPairingApprover>.Instance, new WallStandings(h.DbContextFactory)),
            registry,
            throttle ?? new KioskThrottleRegistry(),
            h.DbContextFactory,
            h.CurrentUser)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
        };
}
