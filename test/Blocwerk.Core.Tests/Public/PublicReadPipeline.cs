// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Access;
using Blocwerk.Web.Access;
using Blocwerk.Web.Endpoints.Feed;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// A test server that runs the read routes the way the app does: authentication, the anonymous request mark, then
/// authorization with the app's own policies and handlers, and only then the route. A request the policy refuses never
/// reaches its handler, so a test here cannot pass by calling a handler nobody could reach.
/// </summary>
internal sealed class PublicReadPipeline : IAsyncDisposable
{
    private readonly WebApplication app;

    private PublicReadPipeline(WebApplication app)
    {
        this.app = app;
        Client = app.GetTestClient();
    }

    /// <summary>Gets a client with no credential; <see cref="SignedIn"/> makes a request a signed-in one.</summary>
    public HttpClient Client { get; }

    /// <summary>Starts the server with <paramref name="publicWalls"/> as the instance switch.</summary>
    /// <param name="publicWalls">The instance switch the policies read.</param>
    /// <param name="services">Registers what the routes resolve.</param>
    /// <param name="routes">Maps the routes under test.</param>
    /// <returns>The running server.</returns>
    public static async Task<PublicReadPipeline> StartAsync(
        PublicWallsSwitch publicWalls, Action<IServiceCollection> services, Action<WebApplication> routes)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production", ContentRootPath = AppContext.BaseDirectory });
        builder.WebHost.UseTestServer();
        builder.Services.AddAuthentication(HeaderSignInHandler.Scheme)
            .AddScheme<AuthenticationSchemeOptions, HeaderSignInHandler>(HeaderSignInHandler.Scheme, null);
        builder.Services.AddAuthorization(AuthenticationServices.AddBlocwerkPolicies);
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddSingleton(publicWalls);
        builder.Services.AddSingleton<IAuthorizationHandler, WallGalleryImageHandler>();
        builder.Services.AddSingleton<IAuthorizationHandler, KioskRouteHandler>();
        builder.Services.AddSingleton<IAuthorizationHandler, AppAdminHandler>();
        builder.Services.AddScoped<AnonymousRequestMark>();
        builder.Services.AddFeedRateLimit();
        services(builder.Services);
        var app = builder.Build();
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseMiddleware<AnonymousRequestMiddleware>();
        app.UseAuthorization();
        routes(app);
        await app.StartAsync();
        return new PublicReadPipeline(app);
    }

    /// <summary>A GET by a signed-in browser user.</summary>
    /// <param name="path">The path and query.</param>
    /// <returns>The request.</returns>
    public static HttpRequestMessage SignedIn(string path) => As("user", path);

    /// <summary>
    /// A GET by <paramref name="who"/>: <c>wall</c>, <c>personal</c> or <c>device</c> for a key, a user id for that user's
    /// browser session, anything else a browser user.
    /// </summary>
    /// <param name="who">The principal, as <see cref="HeaderSignInHandler"/> reads it.</param>
    /// <param name="path">The path and query.</param>
    /// <returns>The request.</returns>
    public static HttpRequestMessage As(string who, string path)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add(HeaderSignInHandler.Header, who);
        return request;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await app.StopAsync();
        await app.DisposeAsync();
    }
}
