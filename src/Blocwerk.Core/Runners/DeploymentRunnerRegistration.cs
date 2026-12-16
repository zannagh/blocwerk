// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Runners;

/// <summary>
/// At start, makes the deployment runner's row match <see cref="DeploymentRunnerOptions"/>: one <see cref="RunnerScope.Deployment"/>
/// runner without owner whose key hash is <see cref="DeploymentRunnerOptions.KeyHash"/>. When the runner is off, has no key, has
/// a refused one, or its key is the instance runner's, the row is revoked, forgets its key and hands back the jobs it held.
/// </summary>
/// <remarks>
/// Registered before <see cref="InstanceRunnerRegistration"/>: a deployment row that still held the key the instance runner is
/// now given lets go of it first, so a key never names two runners.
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

            if (await ConfiguredRunnerRow.RevokeAsync(db, RunnerScope.Deployment, forgetKey: true, ct) is { } revoked)
            {
                await queue.ReleaseRunnerAsync(revoked, ct);
                logger.LogInformation("Deployment 3D runner {RunnerId} revoked", revoked);
            }

            return;
        }

        var row = await ConfiguredRunnerRow.KeyAsync(db, RunnerScope.Deployment, options.Name, "deployment", options.KeyHash!, ct);
        logger.LogInformation("Deployment 3D runner {RunnerId} ({Name}) is ready for its key", row.Id, row.Name);
    }

    /// <summary>Why there is no deployment runner now (empty when it is simply off), or null when its key may be used.</summary>
    private async Task<string?> RefusalAsync(BlocwerkDbContext db, CancellationToken ct)
    {
        if (options.EnabledUnrecognized is { } value)
        {
            return $"RUNNERS__DEPLOYMENT__ENABLED is '{value}', not one of true/false, 1/0, yes/no, on/off";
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

        var taken = hash == recognition.InstanceKeyHash
                    || await db.GpuRunners.AnyAsync(r => r.KeyHash == hash && r.Scope != RunnerScope.Deployment, ct);
        return taken ? "RUNNERS__DEPLOYMENT__KEY is another runner's key (the instance runner's?); give it a key of its own" : null;
    }
}
