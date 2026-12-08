// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Net.Http.Json;
using System.Threading.RateLimiting;
using Blocwerk.Authentication;
using Blocwerk.Authentication.Kiosk;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Visits;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.Endpoints.Feed;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>/api/v1/visit/{token}</c> through the HTTP pipeline (authentication, authorization, antiforgery, MVC filters), not
/// only the action: a signed-in app is told 409 SignedIn even without the guest's antiforgery token, a guest without the
/// token gets 400, and a guest with the token and cookie from <c>GET</c> starts the visit and gets the visit cookie.
/// </summary>
public sealed class VisitApiPipelineTests : IAsyncDisposable
{
    private static readonly string Token = new('a', VisitLinkTokens.Length);
    private static readonly Guid WallId = Guid.NewGuid();
    private readonly IWallVisitService visits = Substitute.For<IWallVisitService>();
    private readonly Dictionary<string, string> jar = new(StringComparer.Ordinal);
    private WebApplication? app;
    private HttpClient? client;

    [Fact]
    public async Task ASignedInApp_IsToldSignedIn_NotAskedForTheGuestsAntiforgeryToken()
    {
        await StartAsync();
        var request = Post(new VisitStartRequest { Claim = Guid.NewGuid() });
        request.Headers.Add("Authorization", "Bearer device");

        var response = await SendAsync(request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("SignedIn", (await response.Content.ReadFromJsonAsync<VisitLinkResponse>())!.State);
        _ = visits.DidNotReceiveWithAnyArgs().RedeemAsync(default!, default);
    }

    [Fact]
    public async Task AGuestWithoutTheAntiforgeryToken_Gets400_AndNothingIsRedeemed()
    {
        await StartAsync();

        var response = await SendAsync(Post(new VisitStartRequest { Claim = Guid.NewGuid() }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        _ = visits.DidNotReceiveWithAnyArgs().RedeemAsync(default!, default);
    }

    [Fact]
    public async Task AGuest_ReadsTheOpenLinkByName_ThenStartsTheVisitWithItsToken_AndGetsTheVisitCookie()
    {
        await StartAsync();
        var claim = Guid.NewGuid();
        visits.RedeemAsync(Token, claim, Arg.Any<CancellationToken>())
            .Returns(new VisitGrant(Guid.NewGuid(), WallId, Guid.NewGuid(), DateTimeOffset.UtcNow.AddHours(1)));

        var read = (await (await SendAsync(new HttpRequestMessage(HttpMethod.Get, $"/api/v1/visit/{Token}"))).Content.ReadFromJsonAsync<VisitLinkResponse>())!;
        Assert.Equal(("Open", (Guid?)null, "The Attic"), (read.State, read.WallId, read.WallName));
        var start = Post(new VisitStartRequest { Claim = claim });
        start.Headers.Add(read.Antiforgery!.Header, read.Antiforgery.Token);

        var response = await SendAsync(start);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var started = (await response.Content.ReadFromJsonAsync<VisitLinkResponse>())!;
        Assert.Equal(("GoToWall", (Guid?)WallId), (started.State, started.WallId));
        Assert.True(jar.ContainsKey(VisitGrantCookie.Name));
    }

    public async ValueTask DisposeAsync()
    {
        client?.Dispose();
        if (app is not null)
        {
            await app.DisposeAsync();
        }
    }

    private static HttpRequestMessage Post(VisitStartRequest body) =>
        new(HttpMethod.Post, $"/api/v1/visit/{Token}/start") { Content = JsonContent.Create(body) };

    private async Task StartAsync()
    {
        visits.LookUpAsync(Token, Arg.Any<CancellationToken>())
            .Returns(new VisitLinkLookup(VisitLinkStatus.Open, Guid.NewGuid(), WallId, "The Attic", DateTimeOffset.UtcNow.AddHours(1), null));
        // The empty builder reads no configuration files, so it starts no file watchers (a CI runner's inotify limit).
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { EnvironmentName = "Production", ContentRootPath = AppContext.BaseDirectory });
        builder.WebHost.UseTestServer();
        var services = builder.Services;
        services.AddLogging();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddAuthentication(BearerTestAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, BearerTestAuthenticationHandler>(BearerTestAuthenticationHandler.SchemeName, _ => { });
        services.AddAuthorization();
        services.AddAntiforgery(o => o.HeaderName = AuthenticationServices.AntiforgeryHeaderName);
        services.AddRateLimiter(o => o.AddPolicy(FeedEndpoints.RateLimitPolicy, _ => RateLimitPartition.GetNoLimiter("test")));
        services.AddControllersWithViews().AddApplicationPart(typeof(VisitApiController).Assembly);
        services.AddSingleton(visits);
        services.AddSingleton<VisitGrantCookie>();
        services.AddScoped(_ => Substitute.For<IKioskContext>());

        app = builder.Build();
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseAntiforgery();
        app.MapControllers();
        await app.StartAsync();
        client = app.GetTestClient();
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
    {
        if (jar.Count > 0)
        {
            request.Headers.Add("Cookie", string.Join("; ", jar.Select(c => $"{c.Key}={c.Value}")));
        }

        var response = await client!.SendAsync(request);
        foreach (var cookie in response.Headers.TryGetValues("Set-Cookie", out var set) ? set : [])
        {
            var pair = cookie.Split(';', 2)[0];
            var at = pair.IndexOf('=');
            jar[pair[..at]] = pair[(at + 1)..];
        }

        return response;
    }
}
