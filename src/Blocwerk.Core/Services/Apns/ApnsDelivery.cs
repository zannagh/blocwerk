// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services.Apns;

/// <summary>
/// Delivers one queued send: retries a throttled or failed send after each of <see cref="RetryDelays"/> (twice by
/// default, 2 s then 10 s), makes a new provider token once when Apple says it expired, deletes the device row when Apple
/// says the token is dead (410 Unregistered, 400 BadDeviceToken / DeviceTokenNotForTopic), and logs and drops anything
/// else. Each try has its own timeout, so a hung connection cannot hold the queue.
/// </summary>
public sealed class ApnsDelivery
{
    /// <summary>The default waits before the second and third try.</summary>
    public static readonly IReadOnlyList<TimeSpan> DefaultRetryDelays = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10)];

    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(10);

    private readonly ApnsClient client;
    private readonly ApnsProviderToken providerToken;
    private readonly IDbContextFactory<BlocwerkDbContext> dbContextFactory;
    private readonly ILogger logger;

    public ApnsDelivery(
        ApnsClient client,
        ApnsProviderToken providerToken,
        IDbContextFactory<BlocwerkDbContext> dbContextFactory,
        ILogger logger,
        IReadOnlyList<TimeSpan>? retryDelays = null)
    {
        this.client = client;
        this.providerToken = providerToken;
        this.dbContextFactory = dbContextFactory;
        this.logger = logger;
        RetryDelays = retryDelays ?? DefaultRetryDelays;
    }

    /// <summary>The waits between tries; their count is the number of retries.</summary>
    public IReadOnlyList<TimeSpan> RetryDelays { get; }

    /// <summary>Delivers <paramref name="job"/> and returns how it ended.</summary>
    public async Task<ApnsOutcome> DeliverAsync(ApnsSendJob job, CancellationToken stoppingToken)
    {
        var retries = 0;
        var tokenRenewed = false;
        while (true)
        {
            var result = await SendOnceAsync(job, stoppingToken);
            switch (result.Outcome)
            {
                case ApnsOutcome.Delivered:
                    return ApnsOutcome.Delivered;
                case ApnsOutcome.Unregistered:
                    await PruneAsync(job, stoppingToken);
                    return ApnsOutcome.Unregistered;
                case ApnsOutcome.ProviderTokenExpired when !tokenRenewed:
                    providerToken.Invalidate(result.ProviderToken);
                    tokenRenewed = true;
                    continue;
                case ApnsOutcome.Retry when retries < RetryDelays.Count:
                    await Task.Delay(RetryDelays[retries++], stoppingToken);
                    continue;
                default:
                    logger.LogWarning(
                        "APNs send to device {DeviceId} dropped: {Outcome}, status {Status}, reason {Reason}.",
                        job.DeviceId, result.Outcome, result.Status, result.Reason);
                    return result.Outcome;
            }
        }
    }

    private async Task<ApnsSendResult> SendOnceAsync(ApnsSendJob job, CancellationToken stoppingToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        cts.CancelAfter(SendTimeout);
        try
        {
            return await client.SendAsync(job, cts.Token);
        }
        catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
        {
            return new ApnsSendResult(ApnsOutcome.Retry, null, "timeout");
        }
    }

    private async Task PruneAsync(ApnsSendJob job, CancellationToken ct)
    {
        try
        {
            // Only while the row still holds the token sent: the app may have registered a new one since.
            await using var db = await dbContextFactory.CreateDbContextAsync(ct);
            await db.ApnsDevices.Where(d => d.Id == job.DeviceId && d.Token == job.Token).ExecuteDeleteAsync(ct);
            logger.LogInformation("APNs token of device {DeviceId} is no longer valid; removed.", job.DeviceId);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to remove the dead APNs token of device {DeviceId}.", job.DeviceId);
        }
    }
}
