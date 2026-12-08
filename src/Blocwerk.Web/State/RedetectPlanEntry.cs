// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Redetect;

namespace Blocwerk.Web.State;

/// <summary>
/// One re-detect plan: whose, of which wall and panel, its cancellation, and how far it is. Running until
/// <see cref="Plan"/> or <see cref="Failure"/> is set; <see cref="Done"/> completes when its run has ended either way.
/// </summary>
public sealed class RedetectPlanEntry(Guid userId, Guid wallId, Guid panelId, DateTimeOffset expiresAt)
{
    private readonly TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int holdsSlot = 1;

    /// <summary>The user who asked for it; nobody else sees it.</summary>
    public Guid UserId { get; } = userId;

    /// <summary>The wall.</summary>
    public Guid WallId { get; } = wallId;

    /// <summary>The panel.</summary>
    public Guid PanelId { get; } = panelId;

    /// <summary>Cancels the run (a discard, or a newer plan for the same panel).</summary>
    public CancellationTokenSource Cancellation { get; } = new();

    /// <summary>When it is forgotten.</summary>
    public DateTimeOffset ExpiresAt { get; set; } = expiresAt;

    /// <summary>The plan, once ready.</summary>
    public PanelRedetectPlan? Plan { get; private set; }

    /// <summary>Why it failed, once it did (a message for the app).</summary>
    public string? Failure { get; private set; }

    /// <summary>Completes when the run has ended (ready, failed or cancelled).</summary>
    public Task Done => done.Task;

    /// <summary>Running, Ready or Failed.</summary>
    public string State => Plan is not null ? "Ready" : Failure is not null ? "Failed" : "Running";

    /// <summary>The run made its plan.</summary>
    public void Succeed(PanelRedetectPlan plan, DateTimeOffset expiresAt)
    {
        (Plan, ExpiresAt) = (plan, expiresAt);
        done.TrySetResult();
    }

    /// <summary>
    /// Gives up the plan's admission slot (<see cref="RedetectPlanRunner"/>) once: true the first time, when the run ends or
    /// a newer plan for the same panel takes the slot over; false after that.
    /// </summary>
    public bool ReleaseSlot() => Interlocked.Exchange(ref holdsSlot, 0) == 1;

    /// <summary>The run failed, or was cancelled.</summary>
    public void Fail(string message)
    {
        Failure = message;
        done.TrySetResult();
    }
}
