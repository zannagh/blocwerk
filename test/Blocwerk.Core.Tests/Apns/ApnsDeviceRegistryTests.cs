// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.Apns;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Apns;

/// <summary>Token registration: one per device key, rotation, a token moving to another key, removal, refusals.</summary>
public sealed class ApnsDeviceRegistryTests
{
    [Fact]
    public async Task Register_StoresTheTokenLowercase_ForTheKey()
    {
        using var h = new WallTestHarness();
        var keyId = await SeedKeyAsync(h);

        Assert.True(await Registry(h).RegisterAsync(h.Owner.Id, keyId, ApnsTestData.Token(1).ToUpperInvariant(), ApnsEnvironment.Sandbox, "https://blocwerk.test/", default));

        await using var db = h.CreateContext();
        var row = await db.ApnsDevices.SingleAsync();
        Assert.Equal(ApnsTestData.Token(1), row.Token);
        Assert.Equal(keyId, row.ApiKeyId);
        Assert.Equal(h.Owner.Id, row.UserId);
        Assert.Equal(ApnsEnvironment.Sandbox, row.Environment);
        Assert.Equal("https://blocwerk.test/", row.InstanceUrl);
    }

    [Fact]
    public async Task Register_AgainWithANewToken_ReplacesTheOldOne()
    {
        using var h = new WallTestHarness();
        var keyId = await SeedKeyAsync(h);
        var registry = Registry(h);

        await registry.RegisterAsync(h.Owner.Id, keyId, ApnsTestData.Token(1), ApnsEnvironment.Production, null, default);
        await registry.RegisterAsync(h.Owner.Id, keyId, ApnsTestData.Token(2), ApnsEnvironment.Production, null, default);

        await using var db = h.CreateContext();
        Assert.Equal([ApnsTestData.Token(2)], await db.ApnsDevices.Select(d => d.Token).ToListAsync());
    }

    [Fact]
    public async Task Register_ATokenHeldByAnotherKey_MovesItToTheCaller()
    {
        using var h = new WallTestHarness();
        var first = await SeedKeyAsync(h);
        var second = await SeedKeyAsync(h);
        var registry = Registry(h);

        await registry.RegisterAsync(h.Owner.Id, first, ApnsTestData.Token(1), ApnsEnvironment.Production, null, default);
        await registry.RegisterAsync(h.Owner.Id, second, ApnsTestData.Token(1), ApnsEnvironment.Production, null, default);

        await using var db = h.CreateContext();
        var row = await db.ApnsDevices.SingleAsync();
        Assert.Equal(second, row.ApiKeyId);
    }

    [Fact]
    public async Task Unregister_RemovesOnlyTheCallersToken_AndNoneIsANoOp()
    {
        using var h = new WallTestHarness();
        var first = await SeedKeyAsync(h);
        var second = await SeedKeyAsync(h);
        var registry = Registry(h);
        await registry.RegisterAsync(h.Owner.Id, first, ApnsTestData.Token(1), ApnsEnvironment.Production, null, default);
        await registry.RegisterAsync(h.Owner.Id, second, ApnsTestData.Token(2), ApnsEnvironment.Production, null, default);

        await registry.UnregisterAsync(first, default);
        await registry.UnregisterAsync(first, default);

        await using var db = h.CreateContext();
        Assert.Equal([second], await db.ApnsDevices.Select(d => d.ApiKeyId).ToListAsync());
    }

    [Fact]
    public async Task DeletingTheDeviceKey_TakesTheTokenWithIt()
    {
        using var h = new WallTestHarness();
        var keyId = await SeedKeyAsync(h);
        await Registry(h).RegisterAsync(h.Owner.Id, keyId, ApnsTestData.Token(1), ApnsEnvironment.Production, null, default);

        await using var db = h.CreateContext();
        db.ApiKeys.Remove(await db.ApiKeys.SingleAsync(k => k.Id == keyId));
        await db.SaveChangesAsync();

        Assert.Empty(await db.ApnsDevices.ToListAsync());
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("not-hex-not-hex-not-hex-not-hex-not-hex", null)]
    [InlineData("abc", null)]
    [InlineData("0123456789abcdef0123456789abcdef0", null)]
    [InlineData("0123456789abcdef0123456789abcdef", "ftp://blocwerk.test")]
    [InlineData("0123456789abcdef0123456789abcdef", "https://user:pw@blocwerk.test")]
    [InlineData("0123456789abcdef0123456789abcdef", "/relative")]
    public async Task Register_RefusesWhatIsNotValid_AndStoresNothing(string? token, string? instanceUrl)
    {
        using var h = new WallTestHarness();
        var keyId = await SeedKeyAsync(h);

        Assert.False(await Registry(h).RegisterAsync(h.Owner.Id, keyId, token, ApnsEnvironment.Production, instanceUrl, default));

        await using var db = h.CreateContext();
        Assert.Empty(await db.ApnsDevices.ToListAsync());
    }

    private static ApnsDeviceRegistry Registry(WallTestHarness h) => new(h.RootContextFactory);

    private static async Task<Guid> SeedKeyAsync(WallTestHarness h)
    {
        if (!await HasWallAsync(h))
        {
            await h.SeedWallAsync(holdCount: 0);
        }

        await using var db = h.CreateContext();
        var owner = await db.Users.SingleAsync(u => u.Id == h.Owner.Id);
        var key = ApnsTestData.AddDeviceKey(db, owner);
        await db.SaveChangesAsync();
        return key.Id;
    }

    private static async Task<bool> HasWallAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return await db.Walls.IgnoreQueryFilters().AnyAsync();
    }
}
