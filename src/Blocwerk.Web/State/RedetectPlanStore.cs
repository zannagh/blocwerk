// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using Blocwerk.Core.Redetect;

namespace Blocwerk.Web.State;

/// <summary>
/// Re-detect plans made over the API, kept between the plan and its apply: the web keeps the plan in the page, an app has
/// no page on the server. In memory, for <see cref="Lifetime"/>, for the user who made it and its panel only; a restart
/// forgets them and the app plans again. One plan per user and panel (a new one replaces it), at most
/// <see cref="MaxPlans"/> in all (the oldest goes first).
/// </summary>
public sealed class RedetectPlanStore(TimeProvider? clock = null)
{
    /// <summary>How long a plan waits for its apply.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

    /// <summary>The most plans kept at once.</summary>
    public const int MaxPlans = 100;

    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly ConcurrentDictionary<Guid, RedetectPlanEntry> plans = new();

    /// <summary>Keeps <paramref name="plan"/> for <paramref name="userId"/>; returns its id and when it expires.</summary>
    public (Guid Id, DateTimeOffset ExpiresAt) Add(Guid userId, PanelRedetectPlan plan)
    {
        var now = time.GetUtcNow();
        foreach (var (id, entry) in plans)
        {
            if (entry.ExpiresAt <= now || (entry.UserId == userId && entry.Plan.PanelId == plan.PanelId))
            {
                plans.TryRemove(id, out _);
            }
        }

        foreach (var (id, _) in plans.OrderBy(p => p.Value.ExpiresAt).Take(Math.Max(0, plans.Count - MaxPlans + 1)))
        {
            plans.TryRemove(id, out _);
        }

        var added = new RedetectPlanEntry(userId, plan, now + Lifetime);
        var planId = Guid.NewGuid();
        plans[planId] = added;
        return (planId, added.ExpiresAt);
    }

    /// <summary>The plan, when it is <paramref name="userId"/>'s, of this wall and panel, and not expired; else null.</summary>
    public PanelRedetectPlan? Find(Guid planId, Guid userId, Guid wallId, Guid panelId) =>
        plans.TryGetValue(planId, out var entry)
        && entry.UserId == userId
        && entry.Plan.WallId == wallId
        && entry.Plan.PanelId == panelId
        && entry.ExpiresAt > time.GetUtcNow()
            ? entry.Plan
            : null;

    /// <summary>True while the plan is kept (whoever's it is).</summary>
    internal bool Contains(Guid planId) => plans.ContainsKey(planId);

    /// <summary>Forgets the plan (after its apply, or when discarded); only its owner's.</summary>
    public void Remove(Guid planId, Guid userId)
    {
        if (plans.TryGetValue(planId, out var entry) && entry.UserId == userId)
        {
            plans.TryRemove(planId, out _);
        }
    }
}
