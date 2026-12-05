// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.Scan.Bench;

/// <summary>The scan routes in memory, as <see cref="WallScanHttpTests"/> host them (key handler, policy, rate limit).</summary>
internal static class BenchHost
{
    public static async Task<WebApplication> StartAsync(ScanScenario s)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<IWallScanService>(s.Service);
        builder.Services.AddWallScanRateLimit();
        builder.Services.AddAuthentication(ApiKeyAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, HeaderApiKeyAuthHandler>(ApiKeyAuthenticationHandler.SchemeName, null);
        builder.Services.AddAuthorization(o => o.AddPolicy(
            BlocwerkPolicies.HumanOrUserApiKey, HumanOrPersonalApiKeyPolicy.Build(new AuthorizationPolicyBuilder())));
        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapWallScans();
        await app.StartAsync();
        return app;
    }

    public static HttpClient Client(WebApplication app)
    {
        var client = app.GetTestClient();
        client.DefaultRequestHeaders.Add(HeaderApiKeyAuthHandler.Header, "personal-write-key");
        return client;
    }
}
