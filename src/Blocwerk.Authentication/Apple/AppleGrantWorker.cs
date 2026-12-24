// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Authentication.Apple;

/// <summary>Runs <see cref="AppleGrantWithdrawal"/> every <see cref="Interval"/>. With nothing to withdraw it says nothing.</summary>
public sealed class AppleGrantWorker(IServiceScopeFactory scopes, ILogger<AppleGrantWorker> logger) : BackgroundService
{
    /// <summary>How often the kept tokens are looked through.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan StartDelay = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(StartDelay, stoppingToken);
            using var timer = new PeriodicTimer(Interval);
            do
            {
                await RunOnceAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutdown.
        }
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            if (await scope.ServiceProvider.GetRequiredService<AppleGrantWithdrawal>().RunAsync(ct) is > 0 and var count)
            {
                logger.LogInformation("Withdrew {Count} Apple sign-ins whose link is gone", count);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Withdrawing Apple sign-ins failed; retrying at the next interval");
        }
    }
}
