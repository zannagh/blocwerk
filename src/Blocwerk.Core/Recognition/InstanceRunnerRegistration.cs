// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Recognition;

/// <summary>
/// At start, makes the instance runner's row (runner protocol 1.2, §1.5) match the deployment: one
/// <see cref="RunnerScope.Instance"/> runner without owner whose key hash is <see cref="RecognitionQueueOptions.InstanceKeyHash"/>.
/// Without a configured key the key of <see cref="RecognitionQueueOptions.InstanceKeyFile"/> is used (generated at the first
/// start). Without either (or with a refused one, <see cref="InstanceKeyPolicy"/>, logged as a warning) the row is revoked,
/// so an old key stops working. Only the hash ever reaches the database or the log.
/// </summary>
/// <remarks>
/// A key never names two runners. When the deployment runner holds the instance key, the instance runner (the older of the
/// two) keeps it: the deployment runner is revoked, forgets the key and hands back its jobs. Any other runner holding it
/// refuses the instance runner instead. Either way the app starts.
/// </remarks>
public sealed class InstanceRunnerRegistration(
    RootDbContextFactory dbContextFactory,
    RecognitionQueueOptions options,
    GpuJobQueue queue,
    ILogger<InstanceRunnerRegistration> logger) : IHostedService
{
    /// <summary>The instance runner's name (it is never shown in the runners UI).</summary>
    public const string RunnerName = "Instance recognition runner";

    public Task StartAsync(CancellationToken cancellationToken) => ApplyAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Creates, re-keys or revokes the instance runner's row.</summary>
    public async Task ApplyAsync(CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        if (InstanceKeySource.Hash(options, logger) is not { } hash)
        {
            await ConfiguredRunnerRow.RevokeAsync(db, RunnerScope.Instance, forgetKey: false, ct);
            if (options.InstanceKeyRefused is { } why)
            {
                logger.LogWarning("RECOGNITION__INSTANCEKEY is refused ({Why}): no instance recognition runner", why);
            }
            else if (options.InstanceKeyFile is null)
            {
                logger.LogInformation("No RECOGNITION__INSTANCEKEY: no instance recognition runner");
            }

            return;
        }

        if (await HeldByAnotherRunnerAsync(db, hash, ct))
        {
            await ConfiguredRunnerRow.RevokeAsync(db, RunnerScope.Instance, forgetKey: false, ct);
            return;
        }

        var row = await ConfiguredRunnerRow.KeyAsync(db, RunnerScope.Instance, RunnerName, "instance", hash, ct);
        logger.LogInformation("Instance recognition runner {RunnerId} is ready for its key", row.Id);
    }

    /// <summary>
    /// Whether a runner other than the instance runner keeps <paramref name="hash"/>. The deployment runner never does: it is
    /// revoked here and lets go of the key.
    /// </summary>
    private async Task<bool> HeldByAnotherRunnerAsync(BlocwerkDbContext db, string hash, CancellationToken ct)
    {
        var holder = await db.GpuRunners.AsNoTracking()
            .Where(r => r.KeyHash == hash && r.Scope != RunnerScope.Instance)
            .Select(r => new { r.Id, r.Scope })
            .FirstOrDefaultAsync(ct);
        if (holder is null)
        {
            return false;
        }

        if (holder.Scope == RunnerScope.Deployment)
        {
            await ConfiguredRunnerRow.RevokeAsync(db, RunnerScope.Deployment, forgetKey: true, ct);
            await queue.ReleaseRunnerAsync(holder.Id, ct);
            logger.LogWarning(
                "RUNNERS__DEPLOYMENT__KEY is the instance runner's key: deployment 3D runner {RunnerId} is revoked; "
                + "give it a key of its own",
                holder.Id);
            return false;
        }

        logger.LogWarning("The instance key is runner {RunnerId}'s key: no instance recognition runner", holder.Id);
        return true;
    }
}
