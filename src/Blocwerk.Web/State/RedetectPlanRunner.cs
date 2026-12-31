// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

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
/// newer plan for the same user and panel; the request's never reaches it. A cancelled run stops its queued job or its
/// wait for a slot and skips the outlining (<c>CancellableHoldDetection</c>). Only a detection already inside the model
/// finishes before the run ends, and its detector slot is held until then: the cap counts real detector work.
/// </remarks>
public sealed class RedetectPlanRunner(
    RedetectPlanStore store,
    IRedetectPlanner planner,
    ILogger<RedetectPlanRunner> logger,
    int maxConcurrent = RedetectPlanRunner.MaxConcurrent,
    int maxQueued = RedetectPlanRunner.MaxQueued,
    Func<Guid, bool>? ownRunnersOnly = null)
{
    // Plans of walls that only use their own runners: they wait for those, outside the server's slots and their count.
    private readonly HashSet<RedetectPlanEntry> unslotted = [];
    /// <summary>Detector runs at once, server-wide.</summary>
    public const int MaxConcurrent = 2;

    /// <summary>Plans that may wait for a slot, server-wide.</summary>
    public const int MaxQueued = 4;

    /// <summary>Plans one user may have running or waiting: one running and one waiting.</summary>
    public const int MaxPerUser = 2;

    private readonly SemaphoreSlim slots = new(maxConcurrent, maxConcurrent);
    private readonly Dictionary<Guid, (SemaphoreSlim Gate, int Holders)> userRuns = [];
    private readonly Dictionary<Guid, int> perUser = [];
    private readonly Lock gate = new();
    private int pending;

    /// <summary>Users with a run gate (tests: idle users' gates are dropped).</summary>
    internal int GatedUsers
    {
        get
        {
            lock (gate)
            {
                return userRuns.Count;
            }
        }
    }

    /// <summary>
    /// Starts a plan for <paramref name="user"/> and answers its id at once, or null when the server's or the user's
    /// plans are all taken. A plan the user still runs for the panel hands its slot over and is cancelled.
    /// </summary>
    public (Guid Id, RedetectPlanEntry Entry)? Start(User user, Guid wallId, Guid panelId)
    {
        (Guid Id, RedetectPlanEntry Entry) added;
        var waitsOnItsOwn = ownRunnersOnly?.Invoke(wallId) == true; // asked outside the lock: it reads the database
        lock (gate)
        {
            var earlier = store.Unfinished(user.Id, panelId);
            var takesOver = earlier?.ReleaseSlot() == true;
            if (!takesOver && !TryAdmit(user.Id))
            {
                return null;
            }

            added = store.Add(user.Id, wallId, panelId);
            if (takesOver)
            {
                // Whether the slot was counted goes on to the new plan.
                if (unslotted.Remove(earlier!))
                {
                    unslotted.Add(added.Entry);
                }
            }
            else if (waitsOnItsOwn)
            {
                unslotted.Add(added.Entry);
                pending--;
            }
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

            if (!unslotted.Remove(entry))
            {
                pending--;
            }

            if (--perUser[entry.UserId] == 0)
            {
                perUser.Remove(entry.UserId);
            }
        }
    }

    /// <summary>
    /// The user's run gate, counted as held by one more run until <see cref="ReturnGate"/>: taking and returning it under
    /// the lock means a gate is only forgotten when no run waits on it or holds it, so a user never gets a second one.
    /// </summary>
    private SemaphoreSlim TakeGate(Guid userId)
    {
        lock (gate)
        {
            var (own, holders) = userRuns.TryGetValue(userId, out var taken) ? taken : (new SemaphoreSlim(1, 1), 0);
            userRuns[userId] = (own, holders + 1);
            return own;
        }
    }

    /// <summary>One run is done with the user's gate; the last one forgets it, so the map does not grow with every user.</summary>
    private void ReturnGate(Guid userId)
    {
        lock (gate)
        {
            var (own, holders) = userRuns[userId];
            if (holders > 1)
            {
                userRuns[userId] = (own, holders - 1);
                return;
            }

            userRuns.Remove(userId);
            own.Dispose();
        }
    }

    private async Task RunAsync(User user, RedetectPlanEntry entry)
    {
        var ct = entry.Cancellation.Token;
        var own = TakeGate(user.Id);
        try
        {
            await own.WaitAsync(ct);
            try
            {
                var slot = ownRunnersOnly?.Invoke(entry.WallId) == true ? null : slots;
                if (slot is not null)
                {
                    await slot.WaitAsync(ct);
                }

                try
                {
                    var plan = await planner.PlanAsync(user, entry.WallId, entry.PanelId, ct);
                    ct.ThrowIfCancellationRequested();
                    entry.Succeed(plan, store.Time.GetUtcNow() + RedetectPlanStore.Lifetime);
                }
                finally
                {
                    slot?.Release();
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
            ReturnGate(user.Id);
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
