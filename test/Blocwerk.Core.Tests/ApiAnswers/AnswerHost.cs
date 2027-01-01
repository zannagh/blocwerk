// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using System.Security.Claims;
using System.Text;
using Blocwerk.Authentication;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Data;
using Blocwerk.Core.Refresh.Review;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>
/// The app's real controllers behind its real policies, called by the wall owner's phone, to hold what they answer against the
/// API description. A service a test does not register is a substitute: these tests are about the answer's shape, not the work.
/// </summary>
internal sealed class AnswerHost : IAsyncDisposable
{
    private readonly WebApplication app;
    private readonly HttpClient client;

    private AnswerHost(WebApplication app)
    {
        this.app = app;
        client = app.GetTestClient();
    }

    /// <summary>Starts the host over a harness whose wall is seeded.</summary>
    /// <param name="h">The database, and the caller: its owner.</param>
    /// <param name="services">Registers what the test sets up itself.</param>
    /// <param name="map">Maps the endpoints outside the controllers that the test calls.</param>
    /// <returns>The running host.</returns>
    public static async Task<AnswerHost> StartAsync(WallTestHarness h, Action<IServiceCollection> services, Action<WebApplication>? map = null)
    {
        // The empty builder reads no configuration files, so it starts no file watchers.
        var builder = WebApplication.CreateEmptyBuilder(
            new WebApplicationOptions { EnvironmentName = "Production", ContentRootPath = AppContext.BaseDirectory });
        builder.WebHost.UseTestServer();
        var (key, _) = await h.ApiKeyService.CreateDeviceKeyAsync(h.Owner.Id, "iPhone");
        builder.Services.AddLogging();
        builder.Services.AddSingleton<ClaimsPrincipal>(DeviceKeyTestPrincipals.Device(key.Id));
        builder.Services.AddAuthentication(ApiKeyAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, OneCallerAuthenticationHandler>(ApiKeyAuthenticationHandler.SchemeName, null);
        builder.Services.AddAuthorization(AuthenticationServices.AddBlocwerkPolicies);
        builder.Services.AddControllers().AddApplicationPart(typeof(ApiErrorResponse).Assembly);
        builder.Services.AddDeviceKeySyncRateLimit();
        builder.Services.AddSingleton<IDbContextFactory<BlocwerkDbContext>>(h.DbContextFactory);
        builder.Services.AddSingleton(h.CurrentUser);
        services(builder.Services);
        AddSubstitutes(builder.Services);

        var app = builder.Build();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        app.MapWallRefreshReviewCrops();
        app.MapWallLookOverCrops();
        map?.Invoke(app);
        await app.StartAsync();
        return new AnswerHost(app);
    }

    /// <summary>Calls a route and fails unless it succeeds with what the description says.</summary>
    /// <param name="method">The method.</param>
    /// <param name="path">The path.</param>
    /// <param name="json">The body, if the route takes one.</param>
    /// <returns>A task.</returns>
    public async Task AnswersAsDescribedAsync(string method, string path, string? json = null)
    {
        using var response = await SendAsync(method, path, json);
        await DescribedAnswer.AssertAsync(response);
    }

    /// <summary>Calls a route that takes a form or a file, and fails unless it succeeds with what the description says.</summary>
    /// <param name="method">The method.</param>
    /// <param name="path">The path.</param>
    /// <param name="content">The body.</param>
    /// <returns>A task.</returns>
    public async Task AnswersAsDescribedAsync(string method, string path, HttpContent content)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path) { Content = content };
        using var response = await client.SendAsync(request);
        await DescribedAnswer.AssertAsync(response);
    }

    /// <summary>The <c>Cache-Control</c> a GET of the route answers with.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The header, or an empty text without one.</returns>
    public async Task<string> CacheControlAsync(string path)
    {
        using var response = await SendAsync("GET", path, null);
        return response.Headers.CacheControl?.ToString() ?? string.Empty;
    }

    /// <summary>Calls a route for its status alone, such as that of a body it refuses.</summary>
    /// <param name="method">The method.</param>
    /// <param name="path">The path.</param>
    /// <param name="json">The body, if the route takes one.</param>
    /// <returns>The status.</returns>
    public async Task<int> StatusAsync(string method, string path, string? json = null)
    {
        using var response = await SendAsync(method, path, json);
        return (int)response.StatusCode;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        client.Dispose();
        await app.StopAsync();
        await app.DisposeAsync();
    }

    private async Task<HttpResponseMessage> SendAsync(string method, string path, string? json)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        return await client.SendAsync(request);
    }

    // Every service interface a controller asks for, and the endpoints' own.
    private static void AddSubstitutes(IServiceCollection services)
    {
        var asked = typeof(ApiErrorResponse).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t))
            .SelectMany(t => t.GetConstructors().Cast<MethodBase>()
                .Concat(t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)))
            .SelectMany(m => m.GetParameters())
            .Select(p => p.ParameterType)
            .Where(t => t is { IsInterface: true, IsVisible: true } && t.Namespace?.StartsWith("Blocwerk.", StringComparison.Ordinal) == true);
        foreach (var type in asked.Append(typeof(IUpdateReviewService)).Distinct())
        {
            services.TryAddSingleton(type, _ => Substitute.For([type], []));
        }
    }
}
