// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.WallTraining;

/// <summary>Deletes expired visitors and runs <see cref="TrainingFileSweep"/> shortly after start and then once a day.</summary>
public sealed class TrainingFileSweeper(TrainingFileSweep sweep, TrainingGuestService guests, ILogger<TrainingFileSweeper> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromDays(1));
        await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
        do
        {
            try
            {
                var expired = await guests.ExpireAsync(stoppingToken);
                if (expired > 0)
                {
                    logger.LogInformation("Wall Training: deleted {Count} visitors not seen for 30 days.", expired);
                }

                var removed = await sweep.SweepAsync(stoppingToken);
                if (removed > 0)
                {
                    logger.LogInformation("Wall Training: removed {Count} leftover files.", removed);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Wall Training: the leftover sweep failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
