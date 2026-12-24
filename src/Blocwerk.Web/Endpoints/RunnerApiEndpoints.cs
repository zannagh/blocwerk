// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Threading.RateLimiting;
using Blocwerk.Authentication.Endpoints;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Runners;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// The pull API of the 3D runners (<see cref="GpuRunner"/>): a runner connects OUT with its
/// <c>bwr_</c> key, says hello, long-polls for work, downloads its claimed job's bundle, reports
/// progress (the lease heartbeat), uploads previews while it trains and then the trained splat. Nothing here authenticates a user:
/// the key names a runner, never a person, and every job-scoped call re-checks that the job is the
/// runner's own claim (a 404 otherwise, a 410 once it was taken away or the runner may no longer train its wall; its
/// <c>reason</c> says whether the job is over for good or went back to the queue).
/// The same endpoints serve the recognition queue (runner protocol 1.2): the claim looks at both queues, and every job-scoped
/// call finds the job in either. Mapped when runners are on or recognition is queued (<c>RECOGNITION__MODE</c> not
/// <c>inprocess</c>); with <c>RUNNERS__MODE=off</c> only the 3D kinds stop.
/// </summary>
public static partial class RunnerApiEndpoints
{
    public const string Prefix = "/api/runners";
    public const string RateLimitPolicy = "runners";

    /// <summary>Seconds a throttled runner is told to wait (<c>Retry-After</c>).</summary>
    public const int RetryAfterSeconds = 10;

    /// <summary>Calls one address may make in a burst (several runners may share a home NAT).</summary>
    public const int AddressBurst = 120;

    /// <summary>
    /// The <c>reason</c> of a 410: the job is over for good (the runner drops its checkpoints), or it went back to the
    /// queue (the runner keeps them, it may claim the job again).
    /// </summary>
    public const string GoneOver = "over";

    /// <inheritdoc cref="GoneOver"/>
    public const string GoneRequeued = "requeued";

    /// <summary>The header carrying the runner process's claim token (generated at runner start).</summary>
    public const string ClaimTokenHeader = "X-Blocwerk-Claim";

    private const string BearerPrefix = "Bearer ";

    public static void MapRunnerApi(this WebApplication app)
    {
        var options = app.Services.GetService<GpuRunnerOptions>() ?? app.Services.GetRequiredService<GpuJobQueue>().Options;
        var recognition = app.Services.GetService<RecognitionQueueOptions>() ?? app.Services.GetRequiredService<RecognitionQueue>().Options;
        if (options.Mode == GpuRunnerMode.Off && recognition.Mode == RecognitionMode.InProcess)
        {
            return;
        }

        app.Services.GetRequiredService<RecognitionModelCatalog>().Warm();
        var group = app.MapGroup(Prefix).AllowAnonymous().DisableAntiforgery().RequireRateLimiting(RateLimitPolicy);
        group.MapPost("/hello", HelloAsync);

        // The claim holds the request for the claim wait (about 25 s) when the queue is empty.
        group.MapPost("/claim", ClaimAsync).WithMetadata(new LongPollEndpoint());
        group.MapGet("/jobs/{jobId:guid}/bundle", BundleAsync);
        group.MapPost("/jobs/{jobId:guid}/progress", ProgressAsync);
        group.MapPut("/jobs/{jobId:guid}/result", ResultAsync);
        group.MapPut("/jobs/{jobId:guid}/preview", PreviewAsync);
        group.MapPost("/jobs/{jobId:guid}/fail", FailAsync);
        group.MapGet("/models/{sha256:length(64)}", ModelAsync);
        group.MapPost("/scans/waiting", WaitingScansAsync);
        MapScanFiles(app);
    }

    /// <summary>
    /// Per address: a token bucket keyed by the remote address ONLY (<see cref="FeedAddress"/>). Nothing from the request (such as the key's
    /// prefix) goes into the key, because before authentication all of it is the caller's to rotate. Once the key
    /// authenticated, <see cref="GpuJobQueue.Calls"/> limits each runner on its own. Registered through
    /// <see cref="RateLimitPolicies"/>, which shares the app's single <c>OnRejected</c> with the API-key login's policy.
    /// </summary>
    public static void AddRunnerRateLimit(this IServiceCollection services) =>
        AddRunnerRateLimit(services, TimeSpan.FromSeconds(10));

    /// <summary>The same policy with its own refill period (tests pass a long one so a slow run is not refilled mid-burst).</summary>
    internal static void AddRunnerRateLimit(IServiceCollection services, TimeSpan replenishmentPeriod)
    {
        AddScanFilesRateLimit(services, replenishmentPeriod);
        services.AddRateLimitPolicy(
            RateLimitPolicy,
            http => RateLimitPartition.GetTokenBucketLimiter(
                FeedAddress.PartitionOf(http.Connection.RemoteIpAddress),
                _ => new TokenBucketRateLimiterOptions
                {
                    TokenLimit = AddressBurst,
                    TokensPerPeriod = 40,
                    ReplenishmentPeriod = replenishmentPeriod,
                    QueueLimit = 0,
                    AutoReplenishment = true,
                }),
            (context, _) =>
            {
                context.HttpContext.Response.Headers.RetryAfter = RetryAfterSeconds.ToString(CultureInfo.InvariantCulture);
                return ValueTask.CompletedTask;
            });
    }

    private static string? Bearer(HttpContext http)
    {
        var header = http.Request.Headers.Authorization.FirstOrDefault();
        return header is not null && header.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase)
            ? header[BearerPrefix.Length..].Trim()
            : null;
    }

    /// <summary>The calling runner, or the answer to give instead: 401 (and a warning line for the audit trail) or 429.</summary>
    private static async Task<(GpuRunner? Runner, IResult Refused)> RunnerAsync(
        HttpContext http, GpuJobQueue queue, ILogger logger, RunnerCallLimiter? calls = null)
    {
        // An address that keeps sending refused keys waits before any key is looked up (one database read each).
        var address = FeedAddress.PartitionOf(http.Connection.RemoteIpAddress);
        if (queue.RefusedKeys.Blocked(address))
        {
            return (null, TooManyRequests(http, "Too many refused runner keys from this address."));
        }

        var runner = await queue.AuthenticateAsync(Bearer(http), http.RequestAborted);
        if (runner is null)
        {
            queue.RefusedKeys.Record(address);
            logger.LogWarning(
                "Runner API {Method} {Path}: key refused from {Address}",
                http.Request.Method, http.Request.Path.Value, http.Connection.RemoteIpAddress);
            return (null, Results.Unauthorized());
        }

        if (!(calls ?? queue.Calls).TryAcquire(runner.Id))
        {
            return (null, TooManyRequests(http, "This runner calls too often."));
        }

        // The calling process's claim token (see GpuJob.ClaimToken); a runner that sends none is not checked.
        runner.ClaimToken = http.Request.Headers[ClaimTokenHeader].FirstOrDefault() is { Length: > 0 and <= 64 } token ? token : null;
        return (runner, Results.Empty);
    }

    private static IResult TooManyRequests(HttpContext http, string detail)
    {
        http.Response.Headers.RetryAfter = RetryAfterSeconds.ToString(CultureInfo.InvariantCulture);
        return Results.Problem(detail, statusCode: StatusCodes.Status429TooManyRequests);
    }

    private static IResult Gone(string detail, string reason) => Results.Problem(
        detail, statusCode: StatusCodes.Status410Gone, extensions: new Dictionary<string, object?> { ["reason"] = reason });

    private static IResult Outcome(HttpContext http, RunnerJobOutcome outcome) => outcome switch
    {
        RunnerJobOutcome.Ok => Results.Ok(new { ok = true }),
        RunnerJobOutcome.Gone => Gone("This job is no longer yours (it went back to the queue).", GoneRequeued),
        RunnerJobOutcome.Over => Gone("This job is over (cancelled, failed or finished); drop what you kept for it.", GoneOver),
        RunnerJobOutcome.TooLarge => Results.Problem("The trained splat is too large.", statusCode: StatusCodes.Status413PayloadTooLarge),
        RunnerJobOutcome.Invalid => Results.Problem("The upload is not a valid .ply or .spz splat.", statusCode: StatusCodes.Status422UnprocessableEntity),
        RunnerJobOutcome.UnsupportedEncoding => Results.Problem(
            "Only Content-Encoding: gzip (or none) is accepted.", statusCode: StatusCodes.Status415UnsupportedMediaType),
        RunnerJobOutcome.UploadInProgress => Results.Problem(
            "Another upload for this job is still running.", statusCode: StatusCodes.Status409Conflict),
        RunnerJobOutcome.ServerBusy => TooManyRequests(http, "The server takes no more uploads right now; retry shortly."),
        RunnerJobOutcome.InsufficientStorage => Results.Problem(
            "The server is short of disk space; retry later.", statusCode: StatusCodes.Status507InsufficientStorage),
        RunnerJobOutcome.PreviewRefused => Results.Problem(
            "This preview is not taken (previews are off or used up, too early, too soon after the last one, or a newer one or the final result is already here); carry on training.",
            statusCode: StatusCodes.Status422UnprocessableEntity),
        _ => Results.NotFound(),
    };
}
