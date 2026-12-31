// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Core.Abstractions;
using Blocwerk.Web.Endpoints;
using Blocwerk.Web.WallTraining;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>The answer to "are these photos yours?" through the HTTP pipeline: who may give it.</summary>
public sealed class TrainingGuestAnswerRouteTests : IAsyncDisposable
{
    private WebApplication? app;
    private HttpClient? client;

    [Theory]
    [InlineData(TrainingGuestAnswerEndpoints.MovePath)]
    [InlineData(TrainingGuestAnswerEndpoints.NotMinePath)]
    public async Task NobodySignedIn_AndARequestWithCredentials_AreRefused(string path)
    {
        await StartAsync();

        var anonymous = await PostAsync(path, header: true, bearer: false);
        var credentials = await PostAsync(path, header: true, bearer: true);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        // An app's session is told there is no such route.
        Assert.Equal(HttpStatusCode.NotFound, credentials.StatusCode);
        Assert.False(credentials.Headers.Contains("Set-Cookie"));
    }

    [Theory]
    [InlineData(BrowserSessionTestHandler.Person, HttpStatusCode.OK, true)]
    [InlineData(BrowserSessionTestHandler.ApiKeyLogin, HttpStatusCode.BadRequest, false)]
    public async Task ABrowserSignedInWithAnApiKey_GivesNoAnswer(string session, HttpStatusCode expected, bool cookie)
    {
        await StartAsync();

        var response = await PostAsync(TrainingGuestAnswerEndpoints.NotMinePath, header: true, bearer: false, session);

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(cookie, response.Headers.Contains("Set-Cookie"));
    }

    public async ValueTask DisposeAsync()
    {
        client?.Dispose();
        if (app is not null)
        {
            await app.DisposeAsync();
        }
    }

    private async Task<HttpResponseMessage> PostAsync(string path, bool header, bool bearer, string? session = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (session is not null)
        {
            request.Headers.Add(BrowserSessionTestHandler.Header, session);
        }

        if (header)
        {
            request.Headers.Add(WallTrainingEndpoints.UploadHeader, "1");
        }

        if (bearer)
        {
            request.Headers.Add("Authorization", "Bearer device");
        }

        return await client!.SendAsync(request);
    }

    private async Task StartAsync()
    {
        // The empty builder reads no configuration files, so it starts no file watchers (a CI runner's inotify limit).
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
        builder.WebHost.UseTestServer();
        var services = builder.Services;
        services.AddLogging();
        services.AddRouting();
        services.AddAuthentication("either")
            .AddPolicyScheme("either", null, o => o.ForwardDefaultSelector = http => http.Request.Headers.Authorization.Count > 0
                ? BearerTestAuthenticationHandler.SchemeName
                : BrowserSessionTestHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, BearerTestAuthenticationHandler>(BearerTestAuthenticationHandler.SchemeName, _ => { })
            .AddScheme<AuthenticationSchemeOptions, BrowserSessionTestHandler>(BrowserSessionTestHandler.SchemeName, _ => { });
        services.AddAuthorization();
        services.AddSingleton(Substitute.For<IKioskContext>());
        services.AddSingleton(Substitute.For<ICurrentUserService>());
        using var store = new WallTestHarness();
        var scenario = await TrainingScenario.SeedAsync(store);
        services.AddSingleton(scenario.Guests());
        app = builder.Build();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapTrainingGuestAnswers();
        await app.StartAsync();
        client = app.GetTestClient();
    }
}
