// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.WallTraining;

/// <summary>
/// Runs hold detection for training photos in the background, one photo at a time: a large photo takes much memory
/// while it is decoded. Closing the page does not stop it, and at start the queue takes up the drafts still waiting.
/// </summary>
public sealed class TrainingDetectionQueue(TrainingDetectionRunner runner, ILogger<TrainingDetectionQueue> logger)
    : BackgroundService, ITrainingDetectionQueue
{
    private readonly TrainingDetectionLine waiting = new();

    public void Enqueue(Guid projectId, Guid ownerId, bool guest = false) => waiting.Add(projectId, ownerId, guest);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            foreach (var (id, owner, guest) in await runner.WaitingAsync(stoppingToken))
            {
                Enqueue(id, owner, guest);
            }
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Wall Training: the waiting photos could not be read.");
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            Guid id;
            try
            {
                id = await waiting.TakeAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }

            try
            {
                await runner.RunAsync(id, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Training project {ProjectId}: the detection run stopped.", id);
            }
        }
    }
}
