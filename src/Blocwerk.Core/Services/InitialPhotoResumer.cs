// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.OwnRunners;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

internal sealed class InitialPhotoResumer(RootDbContextFactory contexts, IServiceScopeFactory scopes,
    HoldSearchJobs jobs, ILogger<InitialPhotoResumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var db = contexts.CreateDbContext();
            var walls = await WallService.PendingPanels(db).OrderBy(p => p.Id)
                .Select(p => p.WallId).Take(32).ToListAsync(stoppingToken);
            await using var scope = scopes.CreateAsyncScope();
            var service = (WallService)scope.ServiceProvider.GetRequiredService<IWallService>();
            foreach (var wall in walls)
            {
                stoppingToken.ThrowIfCancellationRequested();
                service.QueueDetection(wall);
                // A wall that waits for its own runner may wait for hours: the next wall does not wait behind it.
                var waitsOnItsOwn = await OwnRunnersOnlyWalls.AppliesAsync(db, wall, stoppingToken);
                while (!waitsOnItsOwn && jobs.Get(wall)?.Active == true)
                {
                    await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
                }
            }
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Initial hold detection recovery stopped. Pending walls can be retried.");
        }
    }
}
