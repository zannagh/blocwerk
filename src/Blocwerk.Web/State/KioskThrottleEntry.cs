// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.State;

/// <summary>The state of one <see cref="KioskThrottleScope"/>. Not thread-safe: the registry holds its lock around every call.</summary>
/// <param name="scope">The counter's limits.</param>
internal sealed class KioskThrottleEntry(KioskThrottleScope scope)
{
    private readonly List<(KioskThrottleAttempt Attempt, DateTimeOffset At)> tries = [];

    // The newest try that left the list with its window; the escalation is remembered from here when the list is empty.
    private DateTimeOffset lastDropped = DateTimeOffset.MinValue;
    private DateTimeOffset lockedUntil = DateTimeOffset.MinValue;
    private KioskThrottleAttempt? lockedBy;
    private int bursts;

    private DateTimeOffset LastFailure => tries.Count > 0 ? tries[^1].At : lastDropped;

    /// <summary>True while tries are refused.</summary>
    public bool IsLocked(DateTimeOffset now) => lockedUntil > now;

    /// <summary>True once nothing of it matters any more, the escalation included.</summary>
    public bool IsForgotten(DateTimeOffset now) => !IsLocked(now) && now - LastFailure > scope.Memory;

    /// <summary>Counts a try, and starts a lockout when it fills the counter or the counter is full already.</summary>
    public void Count(KioskThrottleAttempt attempt, DateTimeOffset now)
    {
        // An earlier pause is served; giving back a later try must not undo it.
        lockedBy = null;
        if (IsForgotten(now))
        {
            tries.Clear();
            bursts = 0;
        }

        DropOld(now);
        tries.Add((attempt, now));
        if (tries.Count < scope.MaxAttempts)
        {
            return;
        }

        bursts++;
        lockedUntil = now + KioskThrottleRegistry.BackoffFor(scope, bursts);
        lockedBy = attempt;
    }

    /// <summary>Takes a try out again, with the lockout that would not stand without it.</summary>
    /// <returns>True when nothing is left to remember.</returns>
    public bool GiveBack(KioskThrottleAttempt attempt)
    {
        if (tries.RemoveAll(t => ReferenceEquals(t.Attempt, attempt)) > 0
            && lockedBy is not null
            && (ReferenceEquals(lockedBy, attempt) || tries.Count < scope.MaxAttempts))
        {
            lockedUntil = DateTimeOffset.MinValue;
            lockedBy = null;
            bursts--;
        }

        return tries.Count == 0 && bursts == 0;
    }

    // A failure outside the counting window starts a fresh count but KEEPS the bursts, which is what makes the next
    // lockout longer than the last one.
    private void DropOld(DateTimeOffset now)
    {
        var old = scope.Sliding
            ? tries.FindLastIndex(t => now - t.At > scope.Window) + 1
            : tries.Count > 0 && now - tries[0].At > scope.Window ? tries.Count : 0;
        if (old > 0)
        {
            lastDropped = tries[old - 1].At;
            tries.RemoveRange(0, old);
        }
    }
}
