// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.HoldScans;

/// <summary>Shortly after start and then once a day: finishes deletions, then restores missing rows.</summary>
public sealed class HoldScanUpkeepWorker(HoldScanRemover remover, HoldScanRecovery recovery, ILogger<HoldScanUpkeepWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromDays(1));
        await Task.Delay(TimeSpan.FromMinutes(2), stoppingToken);
        do
        {
            try
            {
                await remover.FinishAsync(null, stoppingToken);
                await recovery.RunAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "The upkeep of hold scans failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
