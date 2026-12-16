// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Runners;

/// <summary>
/// At start, makes the deployment runner's row match <see cref="DeploymentRunnerOptions"/>: one <see cref="RunnerScope.Deployment"/>
/// runner without owner whose key hash is <see cref="DeploymentRunnerOptions.KeyHash"/>. When the runner is off, has no key, has
/// a refused one, or its key is the instance runner's (configured or from the key file), the row is revoked, forgets its key and
/// hands back the jobs it held.
/// </summary>
/// <remarks>
/// Registered before <see cref="InstanceRunnerRegistration"/>: a deployment row that still held the key the instance runner is
/// now given lets go of it first, so a key never names two runners. The instance registration enforces the same rule from its
/// side whatever the order (the instance runner keeps the key).
/// </remarks>
public sealed class DeploymentRunnerRegistration(
    RootDbContextFactory dbContextFactory,
    DeploymentRunnerOptions options,
    RecognitionQueueOptions recognition,
    GpuJobQueue queue,
    ILogger<DeploymentRunnerRegistration> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => ApplyAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Creates, re-keys or revokes the deployment runner's row.</summary>
    public async Task ApplyAsync(CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        if (await RefusalAsync(db, ct) is { } why)
        {
            if (why.Length > 0)
            {
                logger.LogWarning("The deployment 3D runner is off: {Why}", why);
            }

            // Handed back on every start, not only the one that revokes: a crash between the two must not leave jobs held.
            if (await ConfiguredRunnerRow.RevokeAsync(db, RunnerScope.Deployment, forgetKey: true, ct) is { } row)
            {
                await queue.ReleaseRunnerAsync(row.Id, ct);
                if (row.RevokedNow)
                {
                    logger.LogInformation("Deployment 3D runner {RunnerId} revoked", row.Id);
                }
            }

            return;
        }

        var keyed = await ConfiguredRunnerRow.KeyAsync(db, RunnerScope.Deployment, options.Name, "deployment", options.KeyHash!, ct);
        logger.LogInformation("Deployment 3D runner {RunnerId} ({Name}) is ready for its key", keyed.Id, keyed.Name);
    }

    /// <summary>Why there is no deployment runner now (empty when it is simply off), or null when its key may be used.</summary>
    private async Task<string?> RefusalAsync(BlocwerkDbContext db, CancellationToken ct)
    {
        if (options.EnabledUnrecognized is not null)
        {
            // The value itself is not logged: a key pasted into the wrong setting must not reach the log.
            return "RUNNERS__DEPLOYMENT__ENABLED is not one of true/false, 1/0, yes/no, on/off";
        }

        if (!options.Enabled)
        {
            return string.Empty;
        }

        if (options.KeyRefused is { } refused)
        {
            return $"RUNNERS__DEPLOYMENT__KEY is refused ({refused})";
        }

        if (options.KeyHash is not { } hash)
        {
            return "RUNNERS__DEPLOYMENT__KEY is not set";
        }

        // The instance key however it is supplied (the key file included), so this runner never takes it from the instance runner.
        // Its registration logs the key file's read; quiet here.
        var taken = hash == InstanceKeySource.Hash(recognition, NullLogger.Instance)
                    || await db.GpuRunners.AnyAsync(r => r.KeyHash == hash && r.Scope != RunnerScope.Deployment, ct);
        return taken ? "RUNNERS__DEPLOYMENT__KEY is another runner's key (the instance runner's?); give it a key of its own" : null;
    }
}
