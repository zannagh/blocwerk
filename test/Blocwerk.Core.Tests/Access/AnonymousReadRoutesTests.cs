// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Web.Access;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;
using NSubstitute;

namespace Blocwerk.Core.Tests.Access;

/// <summary>
/// The anonymous request stamp reaches the other routes a signed-out caller reads (beta videos, avatars, the share pages)
/// and the circuit of a share page, and nothing that writes without a user (sign-in, joining, pairing).
/// </summary>
public sealed class AnonymousReadRoutesTests
{
    private const string WallId = "11111111-1111-1111-1111-111111111111";

    [Theory]
    [InlineData("GET", "/api/beta-videos/22222222-2222-2222-2222-222222222222", true)]
    [InlineData("GET", "/api/beta-videos/22222222-2222-2222-2222-222222222222/thumbnail", true)]
    [InlineData("GET", "/api/beta-videos/22222222-2222-2222-2222-222222222222/hls/index.m3u8", true)]
    [InlineData("HEAD", "/api/beta-videos/22222222-2222-2222-2222-222222222222/hls/seg0.ts", true)]
    [InlineData("POST", "/api/beta-videos/22222222-2222-2222-2222-222222222222", false)]
    [InlineData("GET", "/api/users/22222222-2222-2222-2222-222222222222/avatar", true)]
    [InlineData("HEAD", "/api/users/22222222-2222-2222-2222-222222222222/avatar", true)]
    [InlineData("GET", "/api/users/22222222-2222-2222-2222-222222222222", false)]
    [InlineData("GET", "/api/users/me/devices", false)]
    [InlineData("GET", "/walls/" + WallId + "/shared/tok", true)]
    [InlineData("GET", "/walls/" + WallId + "/shared/tok/3d", true)]
    [InlineData("GET", "/walls/" + WallId + "/shared/tok/inventory", true)]
    [InlineData("GET", "/walls/" + WallId + "/boulders/22222222-2222-2222-2222-222222222222/shared/tok", true)]
    [InlineData("GET", "/walls/" + WallId, true)]
    [InlineData("GET", "/walls/" + WallId + "/boulders/create", false)]
    [InlineData("GET", "/join/tok", false)]
    [InlineData("GET", "/visit/tok", false)]
    [InlineData("GET", "/login", false)]
    [InlineData("POST", "/walls/" + WallId + "/shared/tok", false)]
    public async Task TheStamp_ReachesOnlyTheAnonymousReads(string method, string path, bool marked)
    {
        var http = new DefaultHttpContext();
        http.Request.Method = method;
        http.Request.Path = path;
        var kiosk = Substitute.For<IKioskContext>();
        var mark = new AnonymousRequestMark();

        await new AnonymousRequestMiddleware(_ => Task.CompletedTask).InvokeAsync(http, mark, kiosk);

        Assert.Equal(marked, mark.IsMarked);
    }

    [Fact]
    public async Task ASharePageCircuit_OfASignedOutVisitor_IsMarked_AndFreedWhenTheyLeaveThePage()
    {
        var navigation = new TestNavigation($"https://bw.test/walls/{WallId}/shared/tok");
        var mark = new AnonymousRequestMark();
        using var handler = new AnonymousCircuitHandler(mark, navigation, SignedOut(), Substitute.For<IKioskContext>());

        await handler.OnConnectionUpAsync(null!, default);
        Assert.True(mark.IsMarked);

        navigation.Go($"https://bw.test/walls/{WallId}");
        Assert.True(mark.IsMarked);

        navigation.Go("https://bw.test/login");
        Assert.False(mark.IsMarked);

        navigation.Go($"https://bw.test/walls/{WallId}/boulders/22222222-2222-2222-2222-222222222222/shared/tok?x=1");
        Assert.True(mark.IsMarked);
    }

    [Fact]
    public async Task ACircuit_OfASignedInUser_AKioskOrAVisitorLink_IsNeverMarked()
    {
        var url = $"https://bw.test/walls/{WallId}/shared/tok";
        var signedIn = Substitute.For<AuthenticationStateProvider>();
        signedIn.GetAuthenticationStateAsync()
            .Returns(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity("test"))));
        var kioskContext = Substitute.For<IKioskContext>();
        kioskContext.IsKiosk.Returns(true);
        var visitorContext = Substitute.For<IKioskContext>();
        visitorContext.VisitorExpiresAt.Returns(DateTimeOffset.UtcNow.AddHours(1));
        var marks = new[] { new AnonymousRequestMark(), new AnonymousRequestMark(), new AnonymousRequestMark() };

        await new AnonymousCircuitHandler(marks[0], new TestNavigation(url), signedIn, Substitute.For<IKioskContext>())
            .OnConnectionUpAsync(null!, default);
        await new AnonymousCircuitHandler(marks[1], new TestNavigation(url), SignedOut(), kioskContext)
            .OnConnectionUpAsync(null!, default);
        await new AnonymousCircuitHandler(marks[2], new TestNavigation(url), SignedOut(), visitorContext)
            .OnConnectionUpAsync(null!, default);

        Assert.All(marks, m => Assert.False(m.IsMarked));
    }

    private static AuthenticationStateProvider SignedOut()
    {
        var provider = Substitute.For<AuthenticationStateProvider>();
        provider.GetAuthenticationStateAsync().Returns(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity())));
        return provider;
    }

    private sealed class TestNavigation : NavigationManager
    {
        public TestNavigation(string uri) => Initialize("https://bw.test/", uri);

        public void Go(string uri)
        {
            Uri = uri;
            NotifyLocationChanged(isInterceptedLink: false);
        }

        protected override void NavigateToCore(string uri, NavigationOptions options) => Go(ToAbsoluteUri(uri).ToString());
    }
}
