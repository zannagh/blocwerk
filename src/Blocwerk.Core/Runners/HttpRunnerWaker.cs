// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Runners;

/// <summary>
/// Wakes and releases the installation's scan computer through a hook (<see cref="RunnerWakeHook"/>), keeping the one wake
/// in <see cref="RunnerWakeState"/>. A wake is accepted when the hook answers 2xx; it then waits for a runner to call within
/// <see cref="RunnerWakeOptions.BootTime"/>. A wake that is refused, runs out of tries or sees no runner fails: a cool-down
/// follows. Only a wake the hook accepted and that a runner answered is ever released, after
/// <see cref="RunnerWakeOptions.IdleTime"/> with nothing to do; a release that keeps failing is dropped (the hook's own idle
/// timer is the backstop).
/// </summary>
public sealed class HttpRunnerWaker(
    RootDbContextFactory dbContextFactory,
    RunnerWakeOptions options,
    RunnerWakeHook hook,
    ILogger<HttpRunnerWaker> logger,
    TimeProvider? clock = null) : IRunnerWaker
{
    private readonly TimeProvider time = clock ?? TimeProvider.System;

    private DateTimeOffset Now => time.GetUtcNow();

    /// <inheritdoc />
    public bool Wakes(GpuJobKind kind) => options.Wakes(kind);

    /// <inheritdoc />
    public async Task<RunnerWakeStatus> StatusAsync(CancellationToken ct)
    {
        if (!options.Active)
        {
            return RunnerWakeStatus.Off;
        }

        await using var db = dbContextFactory.CreateDbContext();
        return StatusOf(await db.RunnerWakeStates.AsNoTracking().FirstOrDefaultAsync(ct), Now);
    }

    /// <inheritdoc />
    public async Task WakeAsync(int jobs, string reason, CancellationToken ct)
    {
        if (!options.Active)
        {
            return;
        }

        await using var db = dbContextFactory.CreateDbContext();
        var row = await RowAsync(db, ct);
        if (StatusOf(row, Now).Phase != RunnerWakePhase.Ready)
        {
            return;
        }

        row.Reason = reason;
        row.RequestId = Guid.NewGuid();
        row.RequestedAt = Now;
        row.AcceptedAt = row.RunnerSeenAt = row.IdleSince = row.ReleasedAt = row.NextCallAt = null;
        row.Calls = 0;
        logger.LogInformation("Waking the scan computer for {Jobs} waiting {Reason} jobs (request {RequestId})", jobs, reason, row.RequestId);
        await CallAsync(db, row, jobs, ct);
    }

    /// <inheritdoc />
    public async Task SweepAsync(RunnerWakeFacts facts, CancellationToken ct)
    {
        if (!options.Active)
        {
            return;
        }

        await using var db = dbContextFactory.CreateDbContext();
        var row = await db.RunnerWakeStates.FirstOrDefaultAsync(ct);
        if (row?.RequestId is null || row.ReleasedAt is not null)
        {
            return;
        }

        if (row.RunnerSeenAt is null)
        {
            await WatchBootAsync(db, row, facts, ct);
        }
        else if (row.NextCallAt is not null)
        {
            await RetryReleaseAsync(db, row, facts, ct);
        }
        else
        {
            await WatchIdleAsync(db, row, facts, ct);
        }
    }

    /// <summary>The status a stored wake gives at <paramref name="now"/> (no row: none was ever made).</summary>
    internal static RunnerWakeStatus StatusOf(RunnerWakeState? row, DateTimeOffset now) => row switch
    {
        null => new RunnerWakeStatus(RunnerWakePhase.Ready),
        { CooldownUntil: { } until } when until > now =>
            new RunnerWakeStatus(RunnerWakePhase.CoolingDown, Since: row.FailedAt, Until: until, Failures: row.Failures),
        { RequestId: not null, RunnerSeenAt: null } => new RunnerWakeStatus(RunnerWakePhase.Waking, Since: row.RequestedAt, Failures: row.Failures),
        _ => new RunnerWakeStatus(RunnerWakePhase.Ready, Failures: row.Failures),
    };

    /// <summary>Before a runner called: retries the wake when due, notes the runner it brought up, or fails it after the boot time.</summary>
    private async Task WatchBootAsync(BlocwerkDbContext db, RunnerWakeState row, RunnerWakeFacts facts, CancellationToken ct)
    {
        if (facts.SeenAt > row.RequestedAt)
        {
            if (row.AcceptedAt is null)
            {
                // It came up before the hook took the wake: not this server's wake, so it is never released.
                logger.LogInformation("The scan computer came online before the wake {RequestId} was accepted; dropping the wake", row.RequestId);
                row.RequestId = null;
                row.NextCallAt = null;
            }
            else
            {
                logger.LogInformation("The scan computer is up after wake {RequestId}", row.RequestId);
                row.RunnerSeenAt = Now;
                row.Failures = 0;
            }

            await db.SaveChangesAsync(ct);
            return;
        }

        if (row.NextCallAt is { } next && next <= Now)
        {
            await CallAsync(db, row, facts.Waiting, ct);
        }
        else if (row.AcceptedAt is { } accepted && Now - accepted >= options.BootTime)
        {
            Fail(row, $"no runner called within {(int)options.BootTime.TotalMinutes} minutes");
            await db.SaveChangesAsync(ct);
        }
    }

    /// <summary>A release waiting for its next try: sent when due, but dropped (and the idle time started over) once the runner has work again.</summary>
    private async Task RetryReleaseAsync(BlocwerkDbContext db, RunnerWakeState row, RunnerWakeFacts facts, CancellationToken ct)
    {
        if (!facts.Idle)
        {
            logger.LogInformation("The scan computer of wake {RequestId} has work again; not releasing it", row.RequestId);
            row.NextCallAt = row.IdleSince = null;
            row.Calls = 0;
            await db.SaveChangesAsync(ct);
        }
        else if (row.NextCallAt <= Now)
        {
            await CallAsync(db, row, facts.Waiting, ct);
        }
    }

    /// <summary>After a runner called: counts its idle time and releases it once that reaches <see cref="RunnerWakeOptions.IdleTime"/>.</summary>
    private async Task WatchIdleAsync(BlocwerkDbContext db, RunnerWakeState row, RunnerWakeFacts facts, CancellationToken ct)
    {
        if (!facts.Idle || row.IdleSince is null)
        {
            var idleSince = facts.Idle ? Now : (DateTimeOffset?)null;
            if (idleSince != row.IdleSince)
            {
                row.IdleSince = idleSince;
                await db.SaveChangesAsync(ct);
            }

            return;
        }

        if (Now - row.IdleSince.Value >= options.IdleTime)
        {
            row.Calls = 0;
            await CallAsync(db, row, facts.Waiting, ct);
        }
    }

    /// <summary>Makes one try of the pending call (the wake until a runner called, then the release) and stores the outcome.</summary>
    private async Task CallAsync(BlocwerkDbContext db, RunnerWakeState row, int jobs, CancellationToken ct)
    {
        var release = row.RunnerSeenAt is not null;
        row.Calls++;
        row.NextCallAt = null;
        var result = release
            ? await hook.ReleaseAsync(row.RequestId!.Value, ct)
            : await hook.WakeAsync(row.RequestId!.Value, row.Reason ?? RunnerCapabilities.ProcessScan, Math.Max(jobs, 1), ct);
        if (result == RunnerWakeCallResult.Accepted)
        {
            row.Calls = 0;
            if (release)
            {
                row.ReleasedAt = Now;
                logger.LogInformation("Released the scan computer of wake {RequestId}", row.RequestId);
            }
            else
            {
                row.AcceptedAt = Now;
            }
        }
        else if (result == RunnerWakeCallResult.Retry && row.Calls < options.Retries)
        {
            row.NextCallAt = Now + RunnerWakeOptions.DelayBefore(row.Calls + 1);
        }
        else if (release)
        {
            logger.LogWarning("The release of wake {RequestId} could not be sent; dropping it", row.RequestId);
            row.ReleasedAt = Now;
        }
        else
        {
            Fail(row, result == RunnerWakeCallResult.Refused ? "the wake hook refused it" : $"the wake hook failed {row.Calls} times");
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>Ends the wake as failed and starts the cool-down.</summary>
    private void Fail(RunnerWakeState row, string why)
    {
        row.Failures++;
        row.FailedAt = Now;
        row.CooldownUntil = Now + options.Cooldown;
        logger.LogWarning(
            "The scan computer did not start for wake {RequestId}: {Why}. {Failures} failed wakes in a row; no new wake before {Until}",
            row.RequestId, why, row.Failures, row.CooldownUntil);
        row.RequestId = null;
        row.AcceptedAt = row.NextCallAt = null;
        row.Calls = 0;
    }

    private static async Task<RunnerWakeState> RowAsync(BlocwerkDbContext db, CancellationToken ct)
    {
        if (await db.RunnerWakeStates.FirstOrDefaultAsync(ct) is { } row)
        {
            return row;
        }

        row = new RunnerWakeState();
        db.RunnerWakeStates.Add(row);
        return row;
    }
}
