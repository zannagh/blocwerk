// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>The start route's answer: <c>{ jobId, runner }</c>, with the runner notice null when nothing was queued.</summary>
public class ScanStartRunnerNoticeTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task TheStartRoute_Answers200_WithTheJobAndTheRunnerNotice()
    {
        using var h = new WallTestHarness();
        using var p = new ScanProcessScenario(h);
        var scanId = await p.ReceivePhotoScanAsync();

        var (status, json) = await StartAsync(h.WallId, scanId, p.Service);

        Assert.Equal(StatusCodes.Status200OK, status);
        Assert.Equal(["jobId", "runner"], json.EnumerateObject().Select(e => e.Name));
        Assert.Equal(GpuJobStatus.Queued, (await p.JobAsync(json.GetProperty("jobId").GetGuid())).Status);
        Assert.Equal(["state", "reason", "message", "lastSeenAt"], json.GetProperty("runner").EnumerateObject().Select(e => e.Name));
        Assert.Equal(("None", "NoRunner", ScanRunnerAvailability.NoRunnerText), (
            json.GetProperty("runner").GetProperty("state").GetString(),
            json.GetProperty("runner").GetProperty("reason").GetString(),
            json.GetProperty("runner").GetProperty("message").GetString()));
    }

    [Fact]
    public async Task WhenNothingWasQueued_TheRunnerIsNull()
    {
        var service = Substitute.For<IWallScanProcessService>();
        var jobId = Guid.NewGuid();
        service.StartWithRunnerAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<IReadOnlyList<ScanPanelPhoto>?>(), Arg.Any<CancellationToken>())
            .Returns(new ScanStartOutcome(jobId, null));

        var (status, json) = await StartAsync(Guid.NewGuid(), Guid.NewGuid(), service);

        Assert.Equal(StatusCodes.Status200OK, status);
        Assert.Equal(jobId, json.GetProperty("jobId").GetGuid());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("runner").ValueKind);
    }

    private static async Task<(int Status, JsonElement Body)> StartAsync(Guid wallId, Guid scanId, IWallScanProcessService service)
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        var http = new DefaultHttpContext { RequestServices = services };
        http.Response.Body = new MemoryStream();

        var result = await WallScanProcessEndpoints.StartAsync(wallId, scanId, http, service, None);
        await result.ExecuteAsync(http);

        http.Response.Body.Position = 0;
        using var doc = await JsonDocument.ParseAsync(http.Response.Body);
        return (http.Response.StatusCode, doc.RootElement.Clone());
    }
}
