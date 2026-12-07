// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>Imports the results runners deliver (<see cref="ScanResultHandoff"/>), one at a time, each in its own scope.</summary>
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
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The importer fails the scan itself; this only keeps the worker alive. The sweep offers the job again.
                logger.LogError(ex, "Scan job {JobId}: the delivered result could not be handled", jobId);
            }
        }
    }
}
