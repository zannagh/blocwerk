// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A personal key's permission to log climbs (<see cref="ApiKey.AllowLogging"/>): off unless its owner ticks it, changed by
/// nobody else, and it opens the logging routes only.
/// </summary>
public sealed class PersonalKeyLoggingTests
{
    [Fact]
    public async Task AKey_HasItOnlyWhenTicked_OnCreationOrLater()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        var me = h.Owner.Id;

        var (plain, _) = await h.ApiKeyService.CreateUserKeyAsync(me, me, "Script", null, allowWrite: true);
        var (ticked, _) = await h.ApiKeyService.CreateUserKeyAsync(me, me, "Sync", null, allowLogging: true);
        Assert.Equal((false, true), (plain.AllowLogging, ticked.AllowLogging));

        await h.ApiKeyService.SetLoggingAsync(plain.Id, me, true);
        await h.ApiKeyService.SetLoggingAsync(ticked.Id, me, false);

        Assert.Equal((true, false), ((await ReadAsync(h, plain.Id)).AllowLogging, (await ReadAsync(h, ticked.Id)).AllowLogging));
        Assert.True((await ReadAsync(h, plain.Id)).AllowWrite);
    }

    [Fact]
    public async Task OnlyTheOwner_ChangesIt_AndOnlyOnAPersonalKeyInUse()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        var me = h.Owner.Id;
        var other = await h.AddMemberAsync("other@test", WallRole.Admin);
        var (key, _) = await h.ApiKeyService.CreateUserKeyAsync(me, me, "Script", null);
        var (device, _) = await h.ApiKeyService.CreateDeviceKeyAsync(me, "iPhone: A");
        var (wall, _) = await h.ApiKeyService.CreateWallKeyAsync(h.WallId, me, "Sensor", null);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.ApiKeyService.SetLoggingAsync(key.Id, other.Id, true));
        await h.ApiKeyService.RevokeAsync(key.Id, me);
        foreach (var id in new[] { key.Id, device.Id, wall.Id, Guid.NewGuid() })
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => h.ApiKeyService.SetLoggingAsync(id, me, true));
        }

        Assert.False((await ReadAsync(h, key.Id)).AllowLogging);
    }

    /// <summary>A tablet in a gym and a session signed in with a key cannot give it; a tablet may take it away.</summary>
    [Fact]
    public async Task AKioskAndAKeySession_CannotGiveIt()
    {
        var inner = Substitute.For<IApiKeyService>();
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        var session = Substitute.For<IApiKeySessionContext>();
        session.IsApiKeySession.Returns(true);
        var (id, me) = (Guid.NewGuid(), Guid.NewGuid());

        var onTablet = new KioskGuardedApiKeyService(inner, kiosk);
        await Assert.ThrowsAsync<KioskRestrictedException>(() => onTablet.SetLoggingAsync(id, me, true));
        await Assert.ThrowsAsync<ApiKeySessionRestrictedException>(
            () => new KioskGuardedApiKeyService(inner, Substitute.For<IKioskContext>(), session).SetLoggingAsync(id, me, true));
        await inner.DidNotReceiveWithAnyArgs().SetLoggingAsync(default, default, default);

        await onTablet.SetLoggingAsync(id, me, false);
        await inner.Received(1).SetLoggingAsync(id, me, false);
    }

    [Fact]
    public async Task ThePolicies_LetSuchAKeyLog_AndNothingElse()
    {
        var logging = DeviceKeyPolicies.BuildLoggingApiKey(new AuthorizationPolicyBuilder());
        var key = DeviceKeyTestPrincipals.Logging();

        Assert.True(await AllowsAsync(logging, key));
        Assert.True(await AllowsAsync(logging, DeviceKeyTestPrincipals.Device()));
        Assert.False(await AllowsAsync(logging, DeviceKeyTestPrincipals.Plain()));
        Assert.False(await AllowsAsync(logging, DeviceKeyTestPrincipals.Wall()));
        Assert.False(await AllowsAsync(logging, FeedRouteFixture.SignedIn()));

        Assert.False(await AllowsAsync(DeviceKeyPolicies.BuildDeviceApiKey(new AuthorizationPolicyBuilder()), key));
        Assert.False(await AllowsAsync(HumanOrPersonalApiKeyPolicy.Build(new AuthorizationPolicyBuilder()), key));
        Assert.False(key.IsWritablePersonalKey());
    }

    [Fact]
    public void TheFilter_Answers404ToEveryOtherCaller_AndNoStoreToEveryone()
    {
        foreach (var (who, admitted) in new[]
        {
            (DeviceKeyTestPrincipals.Logging(), true), (DeviceKeyTestPrincipals.Device(), true), (DeviceKeyTestPrincipals.Plain(), false),
            (DeviceKeyTestPrincipals.Wall(), false), (FeedRouteFixture.SignedIn(), false),
        })
        {
            var context = Run(new LoggingKeyOnlyAttribute(), who);
            Assert.Equal(admitted, context.Result is null);
            Assert.Equal("no-store", context.HttpContext.Response.Headers.CacheControl.ToString());
        }
    }

    /// <summary>The key's requests count in its own buckets, as the app's do: enough of them are refused with 429.</summary>
    [Fact]
    public void ItsRequests_AreLimitedPerKey()
    {
        using var write = new DeviceKeyWriteRateLimiter(burst: 2, period: TimeSpan.FromHours(1));
        using var read = new DeviceKeySyncRateLimiter(burst: 2, period: TimeSpan.FromHours(1));
        using var services = new ServiceCollection().AddSingleton(write).AddSingleton(read).BuildServiceProvider();
        var key = DeviceKeyTestPrincipals.Logging(Guid.NewGuid());

        foreach (var limit in new ActionFilterAttribute[] { new DeviceKeyWriteRateLimitAttribute(), new DeviceKeySyncRateLimitAttribute() })
        {
            Assert.Null(Run(limit, key, services).Result);
            Assert.Null(Run(limit, key, services).Result);
            Assert.Equal(StatusCodes.Status429TooManyRequests, Assert.IsType<StatusCodeResult>(Run(limit, key, services).Result).StatusCode);
        }
    }

    private static ActionExecutingContext Run(ActionFilterAttribute filter, ClaimsPrincipal user, IServiceProvider? services = null)
    {
        var http = new DefaultHttpContext { User = user };
        if (services is not null)
        {
            http.RequestServices = services;
        }

        var action = new ActionContext(http, new RouteData(), new ControllerActionDescriptor());
        var context = new ActionExecutingContext(action, [], new Dictionary<string, object?>(), controller: new object());
        filter.OnActionExecuting(context);
        return context;
    }

    private static Task<bool> AllowsAsync(AuthorizationPolicy policy, ClaimsPrincipal user) => DeviceKeySyncPolicyTests.AllowsAsync(policy, user);

    private static async Task<ApiKey> ReadAsync(WallTestHarness h, Guid id)
    {
        await using var db = h.CreateContext();
        return await db.ApiKeys.IgnoreQueryFilters().SingleAsync(k => k.Id == id);
    }
}
