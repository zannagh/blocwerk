// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.State;

/// <summary>
/// Runs re-detect plans in the background, so no request waits the minute or two a plan takes: a plan is kept in
/// <see cref="RedetectPlanStore"/> as running at once and polled until it is ready or failed. At most
/// <see cref="MaxConcurrent"/> detector runs at a time across the server and up to <see cref="MaxQueued"/> more waiting;
/// one user has at most <see cref="MaxPerUser"/> plans running or waiting, and runs one at a time, so one editor cannot
/// take every slot. Beyond either cap a plan is refused (the caller answers 429). A newer plan for the same panel takes
/// over the slot of the user's unfinished one instead of a new slot.
/// </summary>
/// <remarks>
/// Each run has its own cancellation (<see cref="RedetectPlanEntry.Cancellation"/>), cancelled by a discard or by a
/// newer plan for the same user and panel; the request's never reaches it. The detector itself
/// (<c>IHoldDetectionService.DetectHoldsAsync</c>) takes no token, so a detection under way finishes before the run
/// ends, and its detector slot is held until then: the cap counts real detector work.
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

    /// <summary>Plans that may wait for a slot, server-wide.</summary>
    public const int MaxQueued = 4;

    /// <summary>Plans one user may have running or waiting: one running and one waiting.</summary>
    public const int MaxPerUser = 2;

    private readonly SemaphoreSlim slots = new(maxConcurrent, maxConcurrent);
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> userRuns = new();
    private readonly Dictionary<Guid, int> perUser = [];
    private readonly Lock gate = new();
    private int pending;

    /// <summary>Users with a run gate (tests: idle users' gates are dropped).</summary>
    internal int GatedUsers => userRuns.Count;

    /// <summary>
    /// Starts a plan for <paramref name="user"/> and answers its id at once, or null when the server's or the user's
    /// plans are all taken. A plan the user still runs for the panel hands its slot over and is cancelled.
    /// </summary>
    public (Guid Id, RedetectPlanEntry Entry)? Start(User user, Guid wallId, Guid panelId)
    {
        (Guid Id, RedetectPlanEntry Entry) added;
        lock (gate)
        {
            var takesOver = store.Unfinished(user.Id, panelId)?.ReleaseSlot() == true;
            if (!takesOver && !TryAdmit(user.Id))
            {
                return null;
            }

            added = store.Add(user.Id, wallId, panelId);
        }

        _ = Task.Run(() => RunAsync(user, added.Entry));
        return added;
    }

    private bool TryAdmit(Guid userId)
    {
        var own = perUser.GetValueOrDefault(userId);
        if (pending >= maxConcurrent + maxQueued || own >= MaxPerUser)
        {
            return false;
        }

        pending++;
        perUser[userId] = own + 1;
        return true;
    }

    private void Release(RedetectPlanEntry entry)
    {
        lock (gate)
        {
            if (!entry.ReleaseSlot())
            {
                return; // a newer plan for the panel took the slot over
            }

            pending--;
            if (--perUser[entry.UserId] == 0)
            {
                perUser.Remove(entry.UserId);
                DropIdleGate(entry.UserId);
            }
        }
    }

    /// <summary>
    /// Forgets the user's run gate once they have no plan left, so the map does not grow with every user who ever
    /// re-detected. Kept while a run still holds it: a plan taken over by a newer one may still be detecting (the
    /// detector takes no token), and a fresh gate would let the user's next plan run beside it.
    /// </summary>
    private void DropIdleGate(Guid userId)
    {
        if (userRuns.TryGetValue(userId, out var own) && own.CurrentCount == 1)
        {
            userRuns.TryRemove(new KeyValuePair<Guid, SemaphoreSlim>(userId, own));
        }
    }

    private async Task RunAsync(User user, RedetectPlanEntry entry)
    {
        var ct = entry.Cancellation.Token;
        var own = userRuns.GetOrAdd(user.Id, _ => new SemaphoreSlim(1, 1));
        try
        {
            await own.WaitAsync(ct);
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
            finally
            {
                own.Release();
            }
        }
        catch (Exception ex)
        {
            Fail(entry, ex, ct);
        }
        finally
        {
            Release(entry);
        }
    }

    private void Fail(RedetectPlanEntry entry, Exception ex, CancellationToken ct)
    {
        switch (ex)
        {
            case OperationCanceledException when ct.IsCancellationRequested:
                entry.Fail("The plan was cancelled.");
                break;
            case UserFacingException:
                entry.Fail(ex.Message);
                break;
            case UnauthorizedAccessException or KioskRestrictedException:
                entry.Fail("Only the wall's admins and moderators can edit holds.");
                break;
            default:
                logger.LogError(ex, "Re-detect plan on wall {WallId} panel {PanelId} failed", entry.WallId, entry.PanelId);
                entry.Fail(UserFacingException.GenericMessage);
                break;
        }
    }
}
