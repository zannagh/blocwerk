// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;
using Blocwerk.Core.WallTraining.Export;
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

/// <summary>The browser's upload route for a visitor without an account, through the HTTP pipeline.</summary>
public sealed class TrainingGuestUploadRouteTests : IAsyncDisposable
{
    private readonly ITrainingProjectService projects = Substitute.For<ITrainingProjectService>();
    private WebApplication? app;
    private HttpClient? client;

    [Fact]
    public async Task AFormFromAnotherSite_WithoutTheHeader_IsRefused()
    {
        await StartAsync();

        var response = await UploadAsync(header: false);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        _ = projects.DidNotReceiveWithAnyArgs().CreateAsync(Arg.Any<Stream>(), default);
    }

    [Fact]
    public async Task AVisitorUploads_UntilTheHoursLimit()
    {
        await StartAsync();

        for (var i = 0; i < GuestUploadLimit.PerHour; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await UploadAsync(header: true)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await UploadAsync(header: true)).StatusCode);
    }

    public async ValueTask DisposeAsync()
    {
        client?.Dispose();
        if (app is not null)
        {
            await app.DisposeAsync();
        }
    }

    private async Task<HttpResponseMessage> UploadAsync(bool header)
    {
        var form = new MultipartFormDataContent { { new ByteArrayContent([1, 2, 3]), "photo", "wall.jpg" } };
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/wall-training/projects") { Content = form };
        if (header)
        {
            request.Headers.Add(WallTrainingEndpoints.UploadHeader, "1");
        }

        return await client!.SendAsync(request);
    }

    private async Task StartAsync()
    {
        projects.CreateAsync(Arg.Any<Stream>(), Arg.Any<CancellationToken>()).Returns(Guid.NewGuid());
        var visitor = Substitute.For<ITrainingVisitor>();
        visitor.IsGuest.Returns(true);

        // The empty builder reads no configuration files, so it starts no file watchers (a CI runner's inotify limit).
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
        builder.WebHost.UseTestServer();
        var services = builder.Services;
        services.AddLogging();
        services.AddRouting();
        services.AddAuthentication(BearerTestAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, BearerTestAuthenticationHandler>(BearerTestAuthenticationHandler.SchemeName, _ => { });
        services.AddAuthorization(o => o.AddPolicy(BlocwerkPolicies.AppAdmin, p => p.RequireAssertion(_ => false)));
        services.AddSingleton(projects);
        services.AddSingleton(visitor);
        services.AddSingleton(Substitute.For<ITrainingReviewService>());
        services.AddSingleton(Substitute.For<ITrainingExportService>());
        services.AddSingleton(new BlocwerkSettings());
        services.AddSingleton<GuestUploadLimit>();
        app = builder.Build();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapWallTraining();
        await app.StartAsync();
        client = app.GetTestClient();
    }
}
