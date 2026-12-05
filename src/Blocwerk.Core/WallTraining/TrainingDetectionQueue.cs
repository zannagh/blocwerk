// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Threading.Channels;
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
    private readonly Channel<Guid> waiting = Channel.CreateUnbounded<Guid>(new UnboundedChannelOptions { SingleReader = true });

    public void Enqueue(Guid projectId) => waiting.Writer.TryWrite(projectId);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            foreach (var id in await runner.WaitingAsync(stoppingToken))
            {
                Enqueue(id);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Wall Training: the waiting photos could not be read.");
        }

        await foreach (var id in waiting.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await runner.RunAsync(id, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Training project {ProjectId}: the detection run stopped.", id);
            }
        }
    }
}
