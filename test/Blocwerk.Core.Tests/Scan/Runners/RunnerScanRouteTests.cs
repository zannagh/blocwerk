// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Endpoints;

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>A scan job's runner reads the scan file by file (with ranges and hashes) and delivers one zip, which goes to the import.</summary>
public class RunnerScanRouteTests
{
    private const string Api = RunnerApiEndpoints.Prefix;

    [Fact]
    public async Task TheClaimingRunner_ListsAndFetchesTheScan_WithRangesAndHashes()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        await using var host = await RunnerApiTestHost.StartAsync(f);
        var (runner, key) = await f.AddRunnerAsync("pc", walls: h.WallId);
        var (_, other) = await f.AddRunnerAsync("other", walls: h.WallId);
        await ScanJobSeed.CanProcessScansAsync(h, runner);
        var job = await ScanJobSeed.AddAsync(f, h.WallId);
        using var claim = JsonDocument.Parse(await (await host.PostJsonAsync($"{Api}/claim", key, "{}")).Content.ReadAsStringAsync());
        Assert.Equal("process-scan", claim.RootElement.GetProperty("kind").GetString());

        var listing = await host.SendAsync(HttpMethod.Get, $"{Api}/jobs/{job.Id}/scan", key);
        using var list = JsonDocument.Parse(await listing.Content.ReadAsStringAsync());
        var video = ScanJobSeed.Files[ScanJobSeed.Video];
        var range = new HttpRequestMessage(HttpMethod.Get, $"{Api}/jobs/{job.Id}/scan/files/{ScanJobSeed.Video}");
        range.Headers.Range = new RangeHeaderValue(1000, null);
        range.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        var part = await host.Client.SendAsync(range);

        Assert.Equal(job.CaptureId, list.RootElement.GetProperty("scanId").GetGuid());
        Assert.Equal([ScanJobSeed.Depth, ScanJobSeed.Video], list.RootElement.GetProperty("files").EnumerateArray().Select(x => x.GetProperty("name").GetString()));
        Assert.Contains("blocwerk-scan/1", await (await host.SendAsync(HttpMethod.Get, $"{Api}/jobs/{job.Id}/scan/manifest", key)).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.PartialContent, part.StatusCode);
        Assert.Equal(video[1000..], await part.Content.ReadAsByteArrayAsync());
        Assert.Equal(ScanJobSeed.Sha(video), part.Headers.GetValues("X-Content-SHA256").Single());
        Assert.Equal(HttpStatusCode.NotFound, (await host.SendAsync(HttpMethod.Get, $"{Api}/jobs/{job.Id}/scan/files/video/nope.mov", key)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.SendAsync(HttpMethod.Get, $"{Api}/jobs/{job.Id}/scan/files/{ScanJobSeed.Depth}", other)).StatusCode);
    }

    [Fact]
    public async Task ARunnerAsksForItsOldScans_WithItsKey_AndNotForTooMany()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        await using var host = await RunnerApiTestHost.StartAsync(f);
        var (_, key) = await f.AddRunnerAsync("pc", walls: h.WallId);
        var job = await ScanJobSeed.AddAsync(f, h.WallId);
        var body = JsonSerializer.Serialize(new { scanIds = new[] { job.CaptureId, Guid.NewGuid() } });
        var tooMany = JsonSerializer.Serialize(new { scanIds = Enumerable.Range(0, 101).Select(_ => Guid.NewGuid()) });

        var answer = await host.PostJsonAsync($"{Api}/scans/waiting", key, body);

        Assert.Equal($"{{\"waiting\":[\"{job.CaptureId}\"]}}", await answer.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.PostJsonAsync($"{Api}/scans/waiting", "bwr_wrong", body)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await host.PostJsonAsync($"{Api}/scans/waiting", key, tooMany)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await host.PostJsonAsync($"{Api}/scans/waiting", key, "{}")).StatusCode);
    }

    [Fact]
    public async Task ADeliveredZip_IsOfferedToTheImport_AndNotToTheCapturePipeline()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        await using var host = await RunnerApiTestHost.StartAsync(f);
        var (runner, key) = await f.AddRunnerAsync("pc", walls: h.WallId);
        await ScanJobSeed.CanProcessScansAsync(h, runner);
        var job = await ScanJobSeed.AddAsync(f, h.WallId);
        await host.PostJsonAsync($"{Api}/claim", key, "{}");

        var delivered = await host.SendAsync(HttpMethod.Put, $"{Api}/jobs/{job.Id}/result", key, new ByteArrayContent(Zip()));

        Assert.Equal(HttpStatusCode.OK, delivered.StatusCode);
        using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await using var offered = f.ScanResults.ReadAllAsync(wait.Token).GetAsyncEnumerator(wait.Token);
        Assert.True(await offered.MoveNextAsync());
        Assert.Equal(job.Id, offered.Current);
        Assert.Equal(WallCaptureStatus.Processing, await ScanJobSeed.ScanStatusAsync(h, job.CaptureId));
    }

    private static byte[] Zip()
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var entry = zip.CreateEntry("result.json").Open();
            entry.Write("{}"u8);
        }

        return output.ToArray();
    }
}
