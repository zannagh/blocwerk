// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Web.Access;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// What the circuit limits hold while the switch is on: every start and resume of a caller with nothing takes from the
/// start rate, whatever the page; a start on a share page (the start's second argument) is also held live. With the
/// switch off nothing is; signed-in callers and kiosk tablets never are. A start the circuit itself fails is counted out.
/// </summary>
public sealed class AnonymousCircuitCapFilterTests
{
    private const string Base = "https://blocwerk.example/";
    private const string SharePage = Base + "walls/6f1c0a6e-0000-4000-8000-000000000001/shared/a-token";

    [Fact]
    public async Task OnlyAStranger_IsLimited_AndTheSharePageIsTheStartsSecondArgument()
    {
        Assert.True(await AnonymousCircuitCapFilter.IsStrangerAsync(Http()));
        Assert.False(await AnonymousCircuitCapFilter.IsStrangerAsync(Http(signedIn: true)));
        Assert.False(await AnonymousCircuitCapFilter.IsStrangerAsync(Http(kiosk: true)));
        Assert.True(AnonymousCircuitCapFilter.IsSharePage([Base, SharePage, "[]", string.Empty]));
        Assert.False(AnonymousCircuitCapFilter.IsSharePage([Base, Base + "help", "[]", string.Empty]));

        // A state argument that looks like a share path is not the page.
        Assert.False(AnonymousCircuitCapFilter.IsSharePage([Base, Base + "help", "[]", "/walls/6f1c0a6e-0000-4000-8000-000000000001/shared/t"]));
    }

    [Fact]
    public async Task WithTheSwitchOff_EveryStartGoesThrough_WhateverTheCaps()
    {
        var caps = new AnonymousCircuitCaps(perAddress: 0, total: 0);
        var filter = new AnonymousCircuitCapFilter(caps, PublicWallsSwitch.Off);

        for (var i = 0; i < AnonymousCircuitCaps.StartBurst + 2; i++)
        {
            Assert.Equal("started", await filter.InvokeMethodAsync(Invocation($"c{i}", SharePage), Started));
        }
    }

    [Theory]
    [InlineData(AnonymousCircuitCapFilter.StartCircuit)]
    [InlineData(AnonymousCircuitCapFilter.ResumeCircuit)]
    public async Task WithTheSwitchOn_StartsAndResumesOnAnyPage_TakeFromTheStartRate(string method)
    {
        var caps = new AnonymousCircuitCaps(perAddress: 1000, total: 1000);
        var filter = new AnonymousCircuitCapFilter(caps, PublicWallsSwitch.On);

        for (var i = 0; i < AnonymousCircuitCaps.StartBurst; i++)
        {
            await filter.InvokeMethodAsync(Invocation($"c{i}", Base + "help", method), Started);
        }

        await Assert.ThrowsAsync<HubException>(async () => await filter.InvokeMethodAsync(Invocation("late", Base + "help", method), Started));
        Assert.Equal(0, caps.Open);
    }

    [Fact]
    public async Task OverTheLiveCap_AShareStartIsRefused_AndAStartThatFailsIsCountedOut()
    {
        var caps = new AnonymousCircuitCaps(perAddress: 1, total: 10);
        var filter = new AnonymousCircuitCapFilter(caps, PublicWallsSwitch.On);

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await filter.InvokeMethodAsync(Invocation("c1", SharePage), _ => throw new InvalidOperationException("the circuit failed")));
        Assert.Equal(0, caps.Open);

        await filter.InvokeMethodAsync(Invocation("c2", SharePage), Started);
        await Assert.ThrowsAsync<HubException>(async () => await filter.InvokeMethodAsync(Invocation("c3", SharePage), Started));
        Assert.Equal(1, caps.Open);
    }

    [Fact]
    public async Task AShareStartTheLiveCapRefuses_SpendsNoStart_AndAStartTheRateRefuses_HoldsNoLivePlace()
    {
        var caps = new AnonymousCircuitCaps(perAddress: 1, total: 10);
        var filter = new AnonymousCircuitCapFilter(caps, PublicWallsSwitch.On);
        await filter.InvokeMethodAsync(Invocation("held", SharePage), Started);

        // The address's live place is taken: further share starts are refused without spending its starts.
        for (var i = 0; i < AnonymousCircuitCaps.StartBurst * 2; i++)
        {
            await Assert.ThrowsAsync<HubException>(async () => await filter.InvokeMethodAsync(Invocation($"s{i}", SharePage), Started));
        }

        Assert.Equal(1, caps.Open);
        Assert.True(caps.TryStart(System.Net.IPAddress.Parse("203.0.113.9")));

        // Once the starts are used up, a share start is refused and gives its live place back.
        caps.Leave("held");
        while (caps.TryStart(System.Net.IPAddress.Parse("203.0.113.9")))
        {
        }

        await Assert.ThrowsAsync<HubException>(async () => await filter.InvokeMethodAsync(Invocation("late", SharePage), Started));
        Assert.Equal(0, caps.Open);
    }

    [Fact]
    public async Task ASecondStartOnACountedConnection_RefusedOrFailed_LeavesItCounted()
    {
        var caps = new AnonymousCircuitCaps(perAddress: 5, total: 10);
        var filter = new AnonymousCircuitCapFilter(caps, PublicWallsSwitch.On);
        await filter.InvokeMethodAsync(Invocation("same", SharePage), Started);

        // A second start on the same connection whose circuit fails does not uncount the live one.
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await filter.InvokeMethodAsync(Invocation("same", SharePage), _ => throw new InvalidOperationException("the circuit failed")));
        Assert.Equal(1, caps.Open);

        // Nor does one the start rate refuses.
        while (caps.TryStart(System.Net.IPAddress.Parse("203.0.113.9")))
        {
        }

        await Assert.ThrowsAsync<HubException>(async () => await filter.InvokeMethodAsync(Invocation("same", SharePage), Started));
        Assert.Equal(1, caps.Open);
    }

    [Fact]
    public void ARefusedPageLoad_IsToldWhenTheNextOneComesBack()
    {
        Assert.Equal(120, PublicPageBucket.Burst);
        Assert.Equal(120, PublicPageBucket.PerMinute);
        Assert.Equal(1, PublicPageBucket.RetryAfterSeconds);
    }

    [Fact]
    public async Task PublicStartsShareTheLiveLimit_ButSignedInAndPrivateStartsDoNot()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var caps = new AnonymousCircuitCaps(1, 1);
        var filter = new AnonymousCircuitCapFilter(caps, PublicWallsSwitch.On);
        var page = $"{Base}walls/{w.Harness.WallId}";
        var reads = new PublicOnlyDbContextFactory(w.Harness.RootContextFactory, PublicWallsSwitch.On);
        var http = Http();
        http.RequestServices = new ServiceCollection().AddSingleton(reads).AddSingleton(new Blocwerk.Web.Endpoints.PublicWallSet(TimeSpan.Zero)).BuildServiceProvider();
        await filter.InvokeMethodAsync(Invocation("wall", page, http: http), Started);
        Assert.Equal(1, caps.Open);
        await Assert.ThrowsAsync<HubException>(async () => await filter.InvokeMethodAsync(
            Invocation("b", $"{page}/boulders/{w.BoulderId}", http: http), Started));
        await filter.InvokeMethodAsync(Invocation("signed", page, http: Http(signedIn: true)), Started);
        await w.SetPublicAsync(false);
        await filter.InvokeMethodAsync(Invocation("private", page, http: http), Started);
        Assert.Equal(1, caps.Open);
    }

    private static ValueTask<object?> Started(HubInvocationContext context) => ValueTask.FromResult<object?>("started");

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

    private static HubInvocationContext Invocation(string connectionId, string page, string method = AnonymousCircuitCapFilter.StartCircuit, HttpContext? http = null) =>
        new(new TestHubCaller(connectionId, http ?? Http()), new ServiceCollection().BuildServiceProvider(), new CircuitStartHub(),
            typeof(CircuitStartHub).GetMethod(method)!, [Base, page, "[]", string.Empty]);
}
