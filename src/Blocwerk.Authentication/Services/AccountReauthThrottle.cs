using System.Collections.Concurrent;

namespace Blocwerk.Authentication.Services;

/// <summary>
/// The failure cap for what a signed-in person has to prove again (<see cref="AccountProof"/>), kept deliberately
/// separate from the persisted login lockout. Each proof has a count of its own, so a right password never clears the
/// count of wrong codes.
/// </summary>
/// <remarks>
/// Re-auth used to count its failures into <c>ILoginLockoutService</c>, the same per-user counter
/// that guards signing in. That let anybody who found an unattended, signed-in browser type five
/// wrong passwords on the delete page and lock the owner out of logging in for fifteen minutes —
/// a denial of service handed to somebody who was already refused. The two need different answers:
/// the login cap must be persisted, because an attacker there can clear all client state; this one
/// only has to slow down guessing behind a session that is already authenticated, so an in-process
/// counter is enough and it cannot bleed into the account's ability to sign in.
/// </remarks>
public sealed class AccountReauthThrottle
{
    private const int MaxFailures = 5;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    private readonly ConcurrentDictionary<(Guid UserId, AccountProof Proof), AccountReauthFailures> failures = new();

    /// <summary>
    /// Counts one try, before anything is compared. False when the window's tries are used up: then nothing may be
    /// compared. Counting and deciding is one step, so of several tries at the same moment no more get through.
    /// A right one ends with <see cref="Reset"/>.
    /// </summary>
    public bool TryCount(Guid userId, AccountProof proof = AccountProof.StepUp)
    {
        var now = DateTimeOffset.UtcNow;
        var counted = failures.AddOrUpdate(
            (userId, proof),
            _ => new AccountReauthFailures(1, now.Add(Window)),
            (_, state) => state.WindowEndsAt <= now
                ? new AccountReauthFailures(1, now.Add(Window))
                : state with { Count = Math.Min(state.Count, MaxFailures) + 1 });
        return counted.Count <= MaxFailures;
    }

    /// <summary>Clears the window after a right try.</summary>
    public void Reset(Guid userId, AccountProof proof = AccountProof.StepUp)
    {
        failures.TryRemove((userId, proof), out _);
    }
}
