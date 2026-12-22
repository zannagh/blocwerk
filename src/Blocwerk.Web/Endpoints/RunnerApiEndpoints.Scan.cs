// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Threading.RateLimiting;
using Blocwerk.Authentication.Endpoints;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// The scan of a claimed <c>process-scan</c> job, file by file (<c>docs/scan-processing.md</c>, "Scan files"): the listing,
/// the manifest as uploaded, and each file with range requests (a stopped download goes on) and its manifest hash in
/// <c>X-Content-SHA256</c>. A scan has tens of thousands of small files, so these routes have rate limits of their own,
/// per address and per runner, far above the other job routes'.
/// </summary>
public static partial class RunnerApiEndpoints
{
    public const string ScanFilesRateLimitPolicy = "runner-scan-files";

    /// <summary>File calls one address may make at once, refilled every ten seconds.</summary>
    public const int ScanFilesBurst = 4000;

    private static void MapScanFiles(WebApplication app)
    {
        var group = app.MapGroup(Prefix).AllowAnonymous().DisableAntiforgery().RequireRateLimiting(ScanFilesRateLimitPolicy);
        group.MapGet("/jobs/{jobId:guid}/scan", ScanListingAsync);
        group.MapGet("/jobs/{jobId:guid}/scan/manifest", ScanManifestAsync);
        group.MapGet("/jobs/{jobId:guid}/scan/files/{**name}", ScanFileAsync);
    }

    private static void AddScanFilesRateLimit(IServiceCollection services, TimeSpan replenishmentPeriod) =>
        services.AddRateLimitPolicy(
            ScanFilesRateLimitPolicy,
            http => RateLimitPartition.GetTokenBucketLimiter(
                FeedAddress.PartitionOf(http.Connection.RemoteIpAddress),
                _ => new TokenBucketRateLimiterOptions
                {
                    TokenLimit = ScanFilesBurst,
                    TokensPerPeriod = ScanFilesBurst,
                    ReplenishmentPeriod = replenishmentPeriod,
                    QueueLimit = 0,
                    AutoReplenishment = true,
                }),
            (context, _) =>
            {
                context.HttpContext.Response.Headers.RetryAfter = RetryAfterSeconds.ToString(CultureInfo.InvariantCulture);
                return ValueTask.CompletedTask;
            });

    /// <summary>Which of the scans a runner still has files of are needed again (<see cref="GpuJobQueue.WaitingScansAsync"/>).</summary>
    private static async Task<IResult> WaitingScansAsync(
        HttpContext http, [FromBody] RunnerScansAsked asked, [FromServices] GpuJobQueue queue, [FromServices] ILogger<GpuJobQueue> logger)
    {
        var (runner, refused) = await RunnerAsync(http, queue, logger);
        if (runner is null)
        {
            return refused;
        }

        return asked.ScanIds is not { Count: <= RunnerScansAsked.Most } ids
            ? Results.BadRequest(new { error = $"Give scanIds, at most {RunnerScansAsked.Most}." })
            : Results.Json(new RunnerScansWaiting(await queue.WaitingScansAsync(ids, http.RequestAborted)));
    }

    private static async Task<IResult> ScanListingAsync(Guid jobId, HttpContext http, [FromServices] GpuJobQueue queue, [FromServices] ILogger<GpuJobQueue> logger)
    {
        var (runner, refused) = await ScanRunnerAsync(http, queue, logger);
        if (runner is null)
        {
            return refused;
        }

        var (outcome, listing) = await queue.ScanListingForRunnerAsync(runner, jobId, http.RequestAborted);
        return listing is null ? Outcome(http, outcome) : Results.Json(listing);
    }

    private static async Task<IResult> ScanManifestAsync(Guid jobId, HttpContext http, [FromServices] GpuJobQueue queue, [FromServices] ILogger<GpuJobQueue> logger)
    {
        var (runner, refused) = await ScanRunnerAsync(http, queue, logger);
        if (runner is null)
        {
            return refused;
        }

        var (outcome, manifest) = await queue.ScanManifestForRunnerAsync(runner, jobId, http.RequestAborted);
        return manifest is null ? Outcome(http, outcome) : Results.Text(manifest, "application/json", System.Text.Encoding.UTF8);
    }

    private static async Task<IResult> ScanFileAsync(
        Guid jobId, string name, HttpContext http, [FromServices] GpuJobQueue queue, [FromServices] ILogger<GpuJobQueue> logger)
    {
        var (runner, refused) = await ScanRunnerAsync(http, queue, logger);
        if (runner is null)
        {
            return refused;
        }

        var (outcome, path, sha) = await queue.ScanFileForRunnerAsync(runner, jobId, name, http.RequestAborted);
        if (path is null)
        {
            return outcome == RunnerJobOutcome.NotYours ? Results.NotFound() : Outcome(http, outcome);
        }

        http.Response.Headers["X-Content-SHA256"] = sha;
        return Results.File(path, "application/octet-stream", enableRangeProcessing: true);
    }

    private static async Task<(GpuRunner? Runner, IResult Refused)> ScanRunnerAsync(HttpContext http, GpuJobQueue queue, ILogger logger) =>
        GpuJobsOff(queue) ? (null, Outcome(http, RunnerJobOutcome.Over)) : await RunnerAsync(http, queue, logger, queue.ScanFileCalls);
}
