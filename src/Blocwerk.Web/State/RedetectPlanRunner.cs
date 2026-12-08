// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.State;

/// <summary>
/// Runs re-detect plans in the background, so no request waits the minute or two a plan takes: a plan is kept in
/// <see cref="RedetectPlanStore"/> as running at once and polled until it is ready or failed. At most
/// <see cref="MaxConcurrent"/> detector runs at a time across the server; up to <see cref="MaxQueued"/> more wait for a
/// slot, and beyond that a plan is refused (the caller answers 429).
/// </summary>
/// <remarks>
/// Each run has its own cancellation (<see cref="RedetectPlanEntry.Cancellation"/>), cancelled by a discard or by a
/// newer plan for the same user and panel; the request's never reaches it. The detector itself
/// (<c>IHoldDetectionService.DetectHoldsAsync</c>) takes no token, so a detection under way finishes before the run
/// ends, and its slot is held until then: the cap counts real detector work.
/// </remarks>
public sealed class RedetectPlanRunner(
    RedetectPlanStore store,
    IRedetectPlanner planner,
    ILogger<RedetectPlanRunner> logger,
    int maxConcurrent = RedetectPlanRunner.MaxConcurrent,
    int maxQueued = RedetectPlanRunner.MaxQueued)
{
    /// <summary>Detector runs at once, server-wide.</summary>
    public const int MaxConcurrent = 2;

    /// <summary>Plans that may wait for a slot.</summary>
    public const int MaxQueued = 4;

    private readonly SemaphoreSlim slots = new(maxConcurrent, maxConcurrent);
    private int pending;

    /// <summary>
    /// Starts a plan for <paramref name="user"/> and answers its id at once, or null when <see cref="MaxConcurrent"/> runs
    /// and <see cref="MaxQueued"/> waiting plans are taken already.
    /// </summary>
    public (Guid Id, RedetectPlanEntry Entry)? Start(User user, Guid wallId, Guid panelId)
    {
        if (Interlocked.Increment(ref pending) > maxConcurrent + maxQueued)
        {
            Interlocked.Decrement(ref pending);
            return null;
        }

        var (planId, entry) = store.Add(user.Id, wallId, panelId);
        _ = Task.Run(() => RunAsync(user, entry));
        return (planId, entry);
    }

    private async Task RunAsync(User user, RedetectPlanEntry entry)
    {
        var ct = entry.Cancellation.Token;
        try
        {
            await slots.WaitAsync(ct);
            try
            {
                var plan = await planner.PlanAsync(user, entry.WallId, entry.PanelId, ct);
                ct.ThrowIfCancellationRequested();
                entry.Succeed(plan, store.Time.GetUtcNow() + RedetectPlanStore.Lifetime);
            }
            finally
            {
                slots.Release();
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            entry.Fail("The plan was cancelled.");
        }
        catch (Exception ex) when (ex is UserFacingException)
        {
            entry.Fail(ex.Message);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException)
        {
            entry.Fail("Only the wall's admins and moderators can edit holds.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Re-detect plan on wall {WallId} panel {PanelId} failed", entry.WallId, entry.PanelId);
            entry.Fail(UserFacingException.GenericMessage);
        }
        finally
        {
            Interlocked.Decrement(ref pending);
        }
    }
}
