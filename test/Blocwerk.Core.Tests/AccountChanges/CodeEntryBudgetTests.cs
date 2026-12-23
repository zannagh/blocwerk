// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Web.Access;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>Codes entered on the reset page are counted per network address, over all its open pages.</summary>
public class CodeEntryBudgetTests
{
    [Fact]
    public void OneAddress_HasOneBudget_WhateverPagesItOpens()
    {
        using var bucket = new CodeEntryBucket(period: TimeSpan.FromHours(1));
        for (var i = 0; i < CodeEntryBucket.PerMinute; i++)
        {
            Assert.True(Page(bucket, "10.0.0.9").TryTake());
        }

        Assert.False(Page(bucket, "10.0.0.9").TryTake());
        Assert.True(Page(bucket, "10.0.0.10").TryTake());
    }

    [Fact]
    public void ThePage_KeepsItsAddress_WhenTheRequestIsGone()
    {
        using var bucket = new CodeEntryBucket(burst: 1, period: TimeSpan.FromHours(1));
        var requests = new HttpContextAccessor { HttpContext = From("10.0.0.9") };
        var page = new CircuitCodeEntryBudget(requests, bucket, NullLogger<CircuitCodeEntryBudget>.Instance);
        requests.HttpContext = null;

        Assert.True(page.TryTake());
        Assert.False(Page(bucket, "10.0.0.9").TryTake());
    }

    private static CircuitCodeEntryBudget Page(CodeEntryBucket bucket, string address) =>
        new(new HttpContextAccessor { HttpContext = From(address) }, bucket, NullLogger<CircuitCodeEntryBudget>.Instance);

    private static DefaultHttpContext From(string address)
    {
        var http = new DefaultHttpContext();
        http.Connection.RemoteIpAddress = IPAddress.Parse(address);
        return http;
    }
}
