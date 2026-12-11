// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.Apns;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Apns;

/// <summary><c>PUT</c>/<c>DELETE /api/v1/me/devices/apns</c> over the real registry and current-user service.</summary>
public sealed class MeApnsDeviceControllerTests
{
    [Fact]
    public async Task Put_StoresTheTokenForTheCallingKey()
    {
        using var h = new WallTestHarness();
        var keyId = await SeedKeyAsync(h);

        var result = await Controller(h, keyId).Register(new ApnsDeviceRequest(ApnsTestData.Token(1), "sandbox", "https://blocwerk.test"), default);

        Assert.IsType<NoContentResult>(result);
        await using var db = h.CreateContext();
        var row = await db.ApnsDevices.SingleAsync();
        Assert.Equal(keyId, row.ApiKeyId);
        Assert.Equal(h.Owner.Id, row.UserId);
        Assert.Equal(ApnsEnvironment.Sandbox, row.Environment);
    }

    [Theory]
    [InlineData("zz", "production")]
    [InlineData("0123456789abcdef0123456789abcdef", "staging")]
    public async Task Put_RefusesABadTokenOrEnvironment(string token, string environment)
    {
        using var h = new WallTestHarness();
        var keyId = await SeedKeyAsync(h);

        var result = await Controller(h, keyId).Register(new ApnsDeviceRequest(token, environment, null), default);

        var bad = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal(MeApnsDeviceController.InvalidMessage, Assert.IsType<ApiErrorResponse>(bad.Value).Message);
    }

    [Fact]
    public async Task Put_AnswersConflict_WhenTheRetryCollidesToo()
    {
        using var h = new WallTestHarness();
        var keyId = await SeedKeyAsync(h);
        await using (var db = h.CreateContext())
        {
            // Every insert loses, as when concurrent registrations keep winning the unique index: a rival row for the
            // same key is written first, so the insert itself fails on the unique index.
            await db.Database.ExecuteSqlRawAsync(
                "CREATE TRIGGER apns_collide BEFORE INSERT ON \"ApnsDevices\" BEGIN "
                + "INSERT INTO \"ApnsDevices\" (\"Id\", \"UserId\", \"ApiKeyId\", \"Token\", \"Environment\", \"CreatedAtUtc\", \"LastSeenUtc\") "
                + "VALUES (lower(hex(randomblob(16))), NEW.\"UserId\", NEW.\"ApiKeyId\", 'rival', 0, NEW.\"CreatedAtUtc\", NEW.\"LastSeenUtc\"); END;");
        }

        var result = await Controller(h, keyId).Register(new ApnsDeviceRequest(ApnsTestData.Token(1), null, null), default);

        var conflict = Assert.IsType<ConflictObjectResult>(result);
        Assert.Equal(MeApnsDeviceController.ConflictMessage, Assert.IsType<ApiErrorResponse>(conflict.Value).Message);
    }

    [Fact]
    public async Task Put_DoesNotAnswerConflict_ForAFailureThatIsNoUniqueClash()
    {
        using var h = new WallTestHarness();
        await SeedKeyAsync(h);

        // A key that does not exist fails the foreign key, not the unique index.
        await Assert.ThrowsAsync<DbUpdateException>(
            () => Controller(h, Guid.NewGuid()).Register(new ApnsDeviceRequest(ApnsTestData.Token(1), null, null), default));
    }

    [Fact]
    public async Task Delete_RemovesTheCallersToken()
    {
        using var h = new WallTestHarness();
        var keyId = await SeedKeyAsync(h);
        var controller = Controller(h, keyId);
        await controller.Register(new ApnsDeviceRequest(ApnsTestData.Token(1), null, null), default);

        Assert.IsType<NoContentResult>(await controller.Unregister(default));

        await using var db = h.CreateContext();
        Assert.Empty(await db.ApnsDevices.ToListAsync());
    }

    [Theory]
    [InlineData(null, ApnsEnvironment.Production)]
    [InlineData("Production", ApnsEnvironment.Production)]
    [InlineData("sandbox", ApnsEnvironment.Sandbox)]
    [InlineData("development", ApnsEnvironment.Sandbox)]
    public void Environment_DefaultsToProduction(string? value, ApnsEnvironment expected)
    {
        Assert.Equal(expected, MeApnsDeviceController.ParseEnvironment(value));
    }

    private static MeApnsDeviceController Controller(WallTestHarness h, Guid keyId) =>
        new(MeProfileControllerTests.RealCurrentUser(h, h.Owner), new ApnsDeviceRegistry(h.RootContextFactory))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device(keyId) },
            },
        };

    private static async Task<Guid> SeedKeyAsync(WallTestHarness h)
    {
        await h.SeedWallAsync(holdCount: 0);
        await using var db = h.CreateContext();
        var owner = await db.Users.SingleAsync(u => u.Id == h.Owner.Id);
        var key = ApnsTestData.AddDeviceKey(db, owner);
        await db.SaveChangesAsync();
        return key.Id;
    }
}
