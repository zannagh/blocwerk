// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Web.Access;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// Which circuit starts the caps hold: one a caller with nothing starts on a share page while the switch is on. With the
/// switch off nothing is counted; a help page's circuit, a signed-in caller's and a kiosk tablet's never are. A start the
/// circuit itself fails is counted out again.
/// </summary>
public sealed class AnonymousCircuitCapFilterTests
{
    private const string Base = "https://blocwerk.example/";
    private const string SharePage = Base + "walls/6f1c0a6e-0000-4000-8000-000000000001/shared/a-token";

    [Fact]
    public async Task OnlyAStrangersStartOnASharePage_WithTheSwitchOn_IsCounted()
    {
        Assert.True(await CountsAsync(PublicWallsSwitch.On, SharePage));
        Assert.False(await CountsAsync(PublicWallsSwitch.Off, SharePage));
        Assert.False(await CountsAsync(PublicWallsSwitch.On, Base + "help"));
        Assert.False(await CountsAsync(PublicWallsSwitch.On, Base));
        Assert.False(await CountsAsync(PublicWallsSwitch.On, SharePage, signedIn: true));
        Assert.False(await CountsAsync(PublicWallsSwitch.On, SharePage, kiosk: true));
    }

    [Fact]
    public async Task WithTheSwitchOff_EveryStartGoesThrough_WhateverTheCaps()
    {
        var caps = new AnonymousCircuitCaps(perAddress: 0, total: 0);
        var filter = new AnonymousCircuitCapFilter(caps, PublicWallsSwitch.Off);

        Assert.Equal("started", await filter.InvokeMethodAsync(Invocation("c1", SharePage), _ => ValueTask.FromResult<object?>("started")));
    }

    [Fact]
    public async Task OverTheCap_AShareStartIsRefused_AndAStartThatFailsIsCountedOut()
    {
        var caps = new AnonymousCircuitCaps(perAddress: 1, total: 10);
        var filter = new AnonymousCircuitCapFilter(caps, PublicWallsSwitch.On);

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await filter.InvokeMethodAsync(Invocation("c1", SharePage), _ => throw new InvalidOperationException("the circuit failed")));
        Assert.Equal(0, caps.Open);

        await filter.InvokeMethodAsync(Invocation("c2", SharePage), _ => ValueTask.FromResult<object?>("started"));
        await Assert.ThrowsAsync<HubException>(async () =>
            await filter.InvokeMethodAsync(Invocation("c3", SharePage), _ => ValueTask.FromResult<object?>("started")));
        Assert.Equal(1, caps.Open);
    }

    private static Task<bool> CountsAsync(PublicWallsSwitch publicWalls, string page, bool signedIn = false, bool kiosk = false) =>
        AnonymousCircuitCapFilter.CountsAsync(publicWalls, Http(signedIn, kiosk), [Base, page, "[]", string.Empty]);

    private static DefaultHttpContext Http(bool signedIn = false, bool kiosk = false)
    {
        var session = Substitute.For<IKioskContext>();
        session.IsKiosk.Returns(kiosk);
        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(session).BuildServiceProvider(),
            User = signedIn ? new ClaimsPrincipal(new ClaimsIdentity("Cookies")) : new ClaimsPrincipal(new ClaimsIdentity()),
        };
        http.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("203.0.113.9");
        return http;
    }

    private static HubInvocationContext Invocation(string connectionId, string page) =>
        new(new TestHubCaller(connectionId, Http()), new ServiceCollection().BuildServiceProvider(), new CircuitStartHub(),
            typeof(CircuitStartHub).GetMethod(nameof(CircuitStartHub.StartCircuit))!, [Base, page, "[]", string.Empty]);
}
