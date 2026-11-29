// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Kiosk;
using Blocwerk.Authentication.Middleware;
using Blocwerk.Authentication.View3D;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Visits;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.View3DSessions;

/// <summary>
/// The production redeem middleware behind the kiosk middleware, with the real kiosk context, visit and 3D cookies and
/// grant check over the fixture's database. Stand-in endpoints answer with the wall the session may view, so a test
/// sees both what the gate let through and what the session became.
/// </summary>
internal sealed class View3DViewerTestHost : IAsyncDisposable
{
    private readonly WebApplication app;

    private View3DViewerTestHost(WebApplication app)
    {
        this.app = app;
        Client = app.GetTestClient();
    }

    public HttpClient Client { get; }

    public static async Task<View3DViewerTestHost> StartAsync(View3DSessionFixture f)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddSingleton(View3DSessionFixture.Protection);
        builder.Services.AddSingleton(new KioskDeviceCookie(View3DSessionFixture.Protection));
        builder.Services.AddSingleton(new VisitGrantCookie(View3DSessionFixture.Protection));
        builder.Services.AddSingleton(new View3DGrantCookie(View3DSessionFixture.Protection));
        builder.Services.AddSingleton(f.Tokens);
        builder.Services.AddSingleton<TimeProvider>(f.Clock);
        builder.Services.AddSingleton<IDbContextFactory<BlocwerkDbContext>>(f.Harness.DbContextFactory);
        builder.Services.AddSingleton<RootDbContextFactory>(f.Harness.RootContextFactory);
        builder.Services.AddSingleton(f.Store);
        builder.Services.AddSingleton<VisitGrantCheck>();
        builder.Services.AddScoped<IKioskContext, KioskContext>();

        var app = builder.Build();
        app.UseMiddleware<KioskRestrictionMiddleware>();
        app.UseMiddleware<View3DSessionRedeemMiddleware>();
        app.MapGet("/walls/{id}/3d", Echo);
        app.MapGet("/walls/{id}", Echo);
        app.MapGet("/api/walls/{id}/d/view3d/{sha}", Echo);
        app.MapGet("/api/walls/{id}/d/boulders/{sha}", Echo);
        app.MapGet("/api/v1/me/profile", Echo);
        await app.StartAsync();
        return new View3DViewerTestHost(app);
    }

    /// <summary>A GET with <paramref name="cookie"/> (or none), not following redirects.</summary>
    public Task<HttpResponseMessage> GetAsync(string path, string? cookie = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        return Client.SendAsync(request);
    }

    /// <summary>The cookie named <paramref name="name"/> a response set (the 3D one by default), as a Cookie header value.</summary>
    public static string? SetCookie(HttpResponseMessage response, string name = View3DGrantCookie.Name) =>
        response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies.Select(c => c.Split(';')[0]).FirstOrDefault(c => c.StartsWith(name + "=", StringComparison.Ordinal))
            : null;

    public static async Task<string> BodyAsync(HttpResponseMessage response) => await response.Content.ReadAsStringAsync();

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await app.StopAsync();
        await app.DisposeAsync();
    }

    private static async Task<IResult> Echo(IKioskContext kiosk)
    {
        await kiosk.InitializeAsync();
        return Results.Text(KioskViewing.ViewableWallId(kiosk)?.ToString() ?? "none");
    }
}
