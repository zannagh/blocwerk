// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Web.Access;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace Blocwerk.Core.Tests;

/// <summary>The services the visitor avatar route needs, over a test harness, with a clock the test moves.</summary>
internal sealed class VisitorSite
{
    private readonly ServiceProvider services;

    public VisitorSite(WallTestHarness h)
    {
        Keys = new DataProtectedVisitKeys(new EphemeralDataProtectionProvider(), Clock);
        Handles = new VisitHandles(h.RootContextFactory, Clock);
        services = new ServiceCollection()
            .AddSingleton(h.RootContextFactory)
            .AddSingleton(new PublicOnlyDbContextFactory(h.RootContextFactory, Blocwerk.Core.Access.PublicWallsSwitch.On))
            .AddSingleton<IVisitKeys>(Keys)
            .AddSingleton(Handles)
            .AddLogging()
            .BuildServiceProvider();
    }

    public VisitTestClock Clock { get; } = new(DateTimeOffset.UtcNow);

    public DataProtectedVisitKeys Keys { get; }

    public VisitHandles Handles { get; }

    public async Task<VisitorServed?> GetAsync(Guid wallId, string visit, string handle)
    {
        var http = new DefaultHttpContext { RequestServices = services };
        http.Response.Body = new MemoryStream();
        var result = await VisitorAvatarEndpoints.HandleAsync(wallId, visit, handle, http, default);
        Assert.Equal("no-store", http.Response.Headers.CacheControl.ToString());
        if (result is NotFound)
        {
            return null;
        }

        await result.ExecuteAsync(http);
        return new VisitorServed(((MemoryStream)http.Response.Body).ToArray(), http.Response.ContentType, http.Response.Headers.CacheControl.ToString());
    }
}
