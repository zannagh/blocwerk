// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms.Plan;

/// <summary>Looks at the setting plans every few minutes, and once at the start for what a stop left.</summary>
public sealed class SettingPlanWorker(SettingPlanRunner runner, ILogger<SettingPlanWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await runner.RunAsync(stoppingToken);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(e, "The look at the setting plans failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
