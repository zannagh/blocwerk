// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Text;
using System.Text.Json;
using Blocwerk.Authentication;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services.DeviceWrites;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The section write routes through the HTTP pipeline: the bodies as a phone sends them, read by real model binding.</summary>
public sealed class DeviceSectionWritePipelineTests
{
    private static readonly string Day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-3).ToString("yyyy-MM-dd");

    [Fact]
    public async Task ABoulder_IsReadFromTheBody_AndABadOneIsNeverA500()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await using var app = await StartAsync(h, w.Moderator);
        using var client = Client(app);
        var boulders = $"/api/v1/gyms/{w.GymId}/sections/{w.SectionId}/boulders";

        var added = await ReadAsync(
            await client.PostAsync(boulders, Body($$"""{"grade":"6A","holdColor":"red","setOn":"{{Day}}"}""")), HttpStatusCode.OK);

        Assert.Equal(Day, added.GetProperty("setOn").GetString());
        var noColour = await ReadAsync(await client.PostAsync(boulders, Body("""{"grade":"6A"}""")), HttpStatusCode.BadRequest);
        Assert.Equal(SectionBoulderService.ColorMessage, noColour.GetProperty("message").GetString());
        var one = $"/api/v1/gyms/{w.GymId}/boulders/{added.GetProperty("id").GetGuid()}";
        await ReadAsync(await client.PutAsync(one, Body("""{"name":"Dach"}""")), HttpStatusCode.BadRequest);
        await ReadAsync(await client.PostAsync(boulders, Body("""{"grade":"6A","holdColor":"red","setOn":"soon"}""")), HttpStatusCode.BadRequest);
        await ReadAsync(await client.PostAsync(boulders, Body("null")), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AReset_IsUndone_WithAtExactlyAsItWasAnswered()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await using var app = await StartAsync(h, w.Moderator);
        using var client = Client(app);
        var section = $"/api/v1/gyms/{w.GymId}/sections/{w.SectionId}";
        await ReadAsync(await client.PostAsync($"{section}/reset", null), HttpStatusCode.OK);
        var list = await ReadAsync(await client.GetAsync($"{section}/boulders"), HttpStatusCode.OK);
        var at = list.GetProperty("lastReset").GetProperty("at").GetRawText();

        var undone = await ReadAsync(await client.PostAsync($"{section}/undo-reset", Body($$"""{"at":{{at}}}""")), HttpStatusCode.OK);

        Assert.Equal((1, 0), (undone.GetProperty("broughtBack").GetInt32(), undone.GetProperty("left").GetInt32()));
    }

    private static StringContent Body(string json) => new(json, Encoding.UTF8, "application/json");

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(expected == response.StatusCode, $"{(int)response.StatusCode}: {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    private static HttpClient Client(WebApplication app)
    {
        var client = app.GetTestClient();
        client.DefaultRequestHeaders.Add("Authorization", "Bearer device");
        return client;
    }

    private static async Task<WebApplication> StartAsync(WallTestHarness h, User who)
    {
        // The empty builder reads no configuration files, so it starts no file watchers.
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { EnvironmentName = "Production", ContentRootPath = AppContext.BaseDirectory });
        builder.WebHost.UseTestServer();
        Add(builder.Services, h, who);
        var app = builder.Build();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseAntiforgery();
        app.MapControllers();
        await app.StartAsync();
        return app;
    }

    private static void Add(IServiceCollection services, WallTestHarness h, User who)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        services.AddLogging();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddAuthentication(ApiKeyAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, BearerTestAuthenticationHandler>(ApiKeyAuthenticationHandler.SchemeName, _ => { });
        services.AddAuthorization(o => o.AddPolicy(
            BlocwerkPolicies.DeviceApiKey, DeviceKeyPolicies.BuildDeviceApiKey(new AuthorizationPolicyBuilder())));
        services.AddAntiforgery();
        services.AddControllersWithViews().AddApplicationPart(typeof(DeviceGymSectionsController).Assembly);
        services.AddSingleton(new DeviceKeyWriteRateLimiter());
        services.AddSingleton(new DeviceKeySyncRateLimiter());
        services.AddSingleton(current);
        services.AddSingleton<IGymService>(GymKit.ServiceAs(h, who));
        services.AddSingleton<IGymSectionService>(SectionKit.SectionsAs(h, who));
        services.AddSingleton<ISectionBoulderService>(SectionBoulderServiceTests.BouldersAs(h, who));
        services.AddSingleton<IGradeDisputeReader>(new GradeDisputeReader(h.DbContextFactory, current));
        services.AddSingleton(new DeviceWriteReceiptService(h.DbContextFactory));
    }
}
