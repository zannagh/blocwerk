// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Blocwerk.Web;
using Blocwerk.Web.AppApi;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The server's version handling: every answer says which contract versions it serves, and only a client built against
/// an older one than that is told to update. Everything else, no header at all included, passes.
/// </summary>
public sealed class AppApiContractGateTests : IAsyncLifetime
{
    private WebApplication app = null!;
    private HttpClient client = null!;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddAuthorization();
        app = builder.Build();
        app.UseAppApiContract();
        app.MapAppApiInfo();
        app.MapGet("/api/v1/me/walls", () => "walls");
        app.MapGet("/api/runners/jobs", () => "jobs");
        app.MapGet("/walls", () => "page");
        await app.StartAsync();
        client = app.GetTestClient();
    }

    public async Task DisposeAsync() => await app.DisposeAsync();

    [Theory]
    [InlineData("/api/v1/me/walls")]
    [InlineData("/walls")]
    [InlineData("/api/nothing-here")]
    public async Task EveryAnswer_SaysTheContractVersionsServed(string path)
    {
        var response = await client.GetAsync(path);

        Assert.Equal(AppApiContract.Version, Assert.Single(response.Headers.GetValues("X-Blocwerk-Contract")));
        Assert.Equal(AppApiContract.OldestServed, Assert.Single(response.Headers.GetValues("X-Blocwerk-Contract-Oldest")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("1")]
    [InlineData("ios/0.3.0 (contract 1.0.0)")]
    [InlineData("ios/0.3.0 (contract 1.1.0)")]
    [InlineData("ios/9.0.0 (contract 1.99.0)")]
    [InlineData("android/9.0.0 (contract 7.0.0)")]
    [InlineData("something else")]
    [InlineData("ios/0.3.0 (contract 99999999999.0.0)")]
    [InlineData("ios/0.3.0 (contract 0.9.0-beta)")]
    [InlineData("ios/0.1.0 (contract 0.9.0), ios/0.1.0 (contract 0.9.0)")]
    public async Task AClient_NotOlderThanTheOldestServed_IsAnswered(string? header)
    {
        var response = await GetAsync("/api/v1/me/walls", header);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task AHugeHeader_IsNoContractVersion()
    {
        var response = await GetAsync("/api/v1/me/walls", "ios/" + new string('1', 20_000) + " (contract 0.9.0)");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("1.2.0", "1.10.0", true)]
    [InlineData("1.10.0", "1.2.0", false)]
    [InlineData("1.2.0", "1.2.5", false)]
    [InlineData("1.9.0", "2.0.0", true)]
    [InlineData("2.0.0", "1.9.0", false)]
    public void Older_CountsMajorThenMinor_AsNumbers(string client, string other, bool older) =>
        Assert.Equal(older, new ClientContract("ios", Version.Parse(client)).IsOlderThan(Version.Parse(other)));

    [Fact]
    public async Task TheVersionRoute_IsNeverStored() =>
        Assert.True((await client.GetAsync("/api/v1/info")).Headers.CacheControl!.NoStore);

    [Theory]
    [InlineData("Blocwerk/41 CFNetwork/3860.1 Darwin/27.0.0", "ios-unversioned")]
    [InlineData("curl/8.7.1", "none")]
    public void AClientWithoutTheHeader_IsToldApartByItsUserAgent(string userAgent, string platform) =>
        Assert.Equal((platform, "none"), ClientContractMetrics.Tags(string.Empty, userAgent));

    [Fact]
    public async Task AClient_OlderThanTheOldestServed_IsToldToUpdate()
    {
        var response = await GetAsync("/api/v1/me/walls", "ios/0.1.0 (contract 0.9.0)");

        Assert.Equal(HttpStatusCode.UpgradeRequired, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("client-update-required", body.GetProperty("code").GetString());
        Assert.Equal(AppApiContract.OldestServed, body.GetProperty("minimumContract").GetString());
        Assert.False(body.GetProperty("permanent").GetBoolean());
        Assert.False(string.IsNullOrEmpty(body.GetProperty("message").GetString()));
        Assert.True(response.Headers.CacheControl!.NoStore);
    }

    [Theory]
    [InlineData("/api/v1/info")]
    [InlineData("/api/runners/jobs")]
    [InlineData("/walls")]
    public async Task TheVersionRoute_TheRunners_AndPages_AreNeverRefused(string path)
    {
        var response = await GetAsync(path, "ios/0.1.0 (contract 0.9.0)");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task TheVersionRoute_SaysWhatIsServed()
    {
        var body = await client.GetFromJsonAsync<JsonElement>("/api/v1/info");

        Assert.Equal(AppApiContract.Version, body.GetProperty("contractVersion").GetString());
        Assert.Equal(AppApiContract.OldestServed, body.GetProperty("oldestContractVersion").GetString());
    }

    [Theory]
    [InlineData("ios/0.3.0 (contract 1.1.0)", "ios", "1.1")]
    [InlineData("android/1.0 (contract 1.0.3)", "android", "1.0")]
    [InlineData("toaster/1 (contract 1.0.0)", "other", "1.0")]
    [InlineData("ios/0.1.0 (contract 0.9.0)", "ios", "older")]
    [InlineData("ios/9.0.0 (contract 5.3.0)", "ios", "newer")]
    [InlineData("1", "web", "none")]
    [InlineData("", "none", "none")]
    [InlineData("garbage", "other", "none")]
    public void TheMetricsTags_StayFew_WhateverAClientSends(string header, string platform, string contract) =>
        Assert.Equal((platform, contract), ClientContractMetrics.Tags(header, userAgent: string.Empty));

    private Task<HttpResponseMessage> GetAsync(string path, string? header)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (header is not null)
        {
            request.Headers.TryAddWithoutValidation("X-Blocwerk-Client", header);
        }

        return client.SendAsync(request);
    }
}
