// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>Imports the delivered results (<see cref="ScanResultHandoff"/>), one at a time, each in its own scope.</summary>
public sealed class ScanResultImportWorker(ScanResultHandoff handoff, IServiceScopeFactory scopes, ILogger<ScanResultImportWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var jobId in handoff.ReadAllAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var outcome = await scope.ServiceProvider.GetRequiredService<ScanResultImporter>().ImportAsync(jobId, stoppingToken);
                logger.LogInformation("Scan job {JobId}: delivered result handled, scan {ScanId} is {Status}", jobId, outcome.ScanId, outcome.Status);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                // Only keeps the worker alive (only a shutdown may end it: a stopped worker stops the app). The importer fails
                // the scan itself; one it left Importing (a timeout, say) is marked failed by the sweep. Retry imports it.
                logger.LogError(ex, "Scan job {JobId}: the delivered result could not be handled", jobId);
            }
        }
    }
}
