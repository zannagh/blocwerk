// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.AppleSignIn;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services.Apns;

/// <summary>
/// Drains the <see cref="ApnsSendQueue"/> with a few sends in flight at once, through <see cref="ApnsDelivery"/>. Does
/// nothing, after one startup log line, while the APNs key is not configured, is not a valid P-256 key, or this is the
/// staging copy; nothing is queued in those cases either.
/// </summary>
public sealed class ApnsSenderBackgroundService : BackgroundService
{
    /// <summary>The name of the HTTP/2 client registered for Apple.</summary>
    public const string HttpClientName = "apns";

    private const int MaxConcurrentSends = 6;

    private readonly IDbContextFactory<BlocwerkDbContext> dbContextFactory;
    private readonly ApnsSendQueue queue;
    private readonly ApnsOptions options;
    private readonly IHttpClientFactory httpClientFactory;
    private readonly ILogger<ApnsSenderBackgroundService> logger;

    public ApnsSenderBackgroundService(
        RootDbContextFactory dbContextFactory,
        ApnsSendQueue queue,
        ApnsOptions options,
        IHttpClientFactory httpClientFactory,
        ILogger<ApnsSenderBackgroundService> logger)
    {
        this.dbContextFactory = dbContextFactory;
        this.queue = queue;
        this.options = options;
        this.httpClientFactory = httpClientFactory;
        this.logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (CreateDelivery() is not { } delivery)
        {
            return;
        }

        // Not disposed: background sends release it in their finally, also during shutdown.
        var concurrency = new SemaphoreSlim(MaxConcurrentSends);
        var inflight = new List<Task>();
        await foreach (var job in queue.ReadAllAsync(stoppingToken))
        {
            await concurrency.WaitAsync(stoppingToken);
            inflight.Add(Task.Run(() => DeliverAsync(delivery, job, concurrency, stoppingToken), stoppingToken));
            inflight.RemoveAll(t => t.IsCompleted);
        }

        try
        {
            await Task.WhenAll(inflight);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "APNs sender drain ended with sends cancelled by shutdown.");
        }
    }

    private ApnsDelivery? CreateDelivery()
    {
        if (options.Suppressed)
        {
            logger.LogInformation("APNs is suppressed: this is the staging copy. Nothing is sent.");
            return null;
        }

        if (!options.IsConfigured)
        {
            logger.LogWarning(
                "APNs is off: no key configured (set APNS__KEYID, APNS__TEAMID, APNS__PRIVATEKEY). Device tokens are stored, nothing is sent.");
            return null;
        }

        if (AppleSigningKey.TryLoad(options.PrivateKey) is not { } key)
        {
            logger.LogError("APNs is off: APNS__PRIVATEKEY is not a P-256 private key (.p8). Nothing is sent.");
            return null;
        }

        var token = new ApnsProviderToken(key, options.KeyId, options.TeamId);
        var client = new ApnsClient(httpClientFactory.CreateClient(HttpClientName), token, options.EffectiveTopic);
        logger.LogInformation("APNs is on: key {KeyId}, topic {Topic}.", options.KeyId.Trim(), options.EffectiveTopic);
        return new ApnsDelivery(client, token, dbContextFactory, logger);
    }

    private async Task DeliverAsync(ApnsDelivery delivery, ApnsSendJob job, SemaphoreSlim concurrency, CancellationToken ct)
    {
        try
        {
            await delivery.DeliverAsync(job, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Shutdown.
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "APNs send to device {DeviceId} failed; dropped.", job.DeviceId);
        }
        finally
        {
            concurrency.Release();
        }
    }
}
