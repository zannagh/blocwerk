namespace Blocwerk.Web.State;

/// <summary>
/// In-memory, app-wide brute-force throttle for the two kiosk endpoints that take a secret: the
/// registration key and a member's kiosk PIN.
/// </summary>
/// <remarks>
/// Deliberately NOT <c>ILoginLockoutService</c>. That one records failures on the USER row
/// (<c>FailedAuthCount</c>/<c>LockoutUntil</c>), which would let anybody standing at a public tablet
/// lock a member out of their real account by mistyping a 4-digit PIN five times — a denial of
/// service handed to every passer-by. The counter therefore lives in memory only and nothing about
/// it touches the database.
/// <para>
/// <b>Three properties do the work.</b> First, the lockout is EXPONENTIAL in the number of consecutive
/// failure bursts, not a flat minute: a flat minute after five tries is 7,200 guesses a day against
/// a four-digit PIN, which is most of the space, and the whole point of keeping this out of the user
/// row is that nobody is ever notified that it is happening. Second, every attempt is counted
/// against SEVERAL scopes at once (see <see cref="KioskThrottleScope"/>): a per-target counter, and
/// a per-device counter that a round-robin across every consenting member cannot escape. Third, a PIN try also counts
/// for <see cref="SlowWindow"/>, so tries paced to stay below the short counters are bounded as well.
/// </para>
/// <para>
/// <b>A try is counted before the secret is checked</b> (<see cref="TryBegin"/>), in the same step that asks whether
/// one is allowed, so tries that arrive together are counted together. The caller then reports a success
/// (<see cref="Succeeded"/>) or gives the try back (<see cref="GiveBack(KioskThrottleAttempt)"/>); a wrong secret needs no further call. A try
/// during a lockout is refused, is not counted, and makes the lockout no longer.
/// </para>
/// <para>
/// Singleton so it spans every circuit and request on this instance, mirroring
/// <see cref="EditActivityRegistry"/>. Losing it on restart is acceptable: it caps online guessing,
/// and the PIN is only ever one factor on a device that already holds a valid kiosk key.
/// </para>
/// </remarks>
public sealed partial class KioskThrottleRegistry
{
    /// <summary>Failures tolerated inside a scope's window before it is locked out.</summary>
    public const int MaxAttempts = 5;

    /// <summary>How long failures accumulate for.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    /// <summary>The FIRST lockout. Each further consecutive burst doubles it.</summary>
    public static readonly TimeSpan Lockout = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The ceiling on the doubling. Long enough to make sustained guessing pointless, short enough
    /// that a member who genuinely forgot their PIN is not locked out for the evening.
    /// </summary>
    public static readonly TimeSpan MaxLockout = TimeSpan.FromMinutes(30);

    /// <summary>
    /// How long the escalation is remembered after the last failure. Without this, waiting out one
    /// lockout would reset the doubling and the backoff would never actually bite; with it, an
    /// attacker has to go quiet for an hour to get back to a one-minute lockout, and an honest
    /// person who fumbles a PIN once a week never notices it at all.
    /// </summary>
    public static readonly TimeSpan BurstMemory = TimeSpan.FromHours(1);

    /// <summary>
    /// Entries are kept for their scope's <see cref="KioskThrottleScope.Memory"/> after their last failure, so the map
    /// is pruned on write once it grows past this. Only expired entries are dropped.
    /// </summary>
    private const int PruneThreshold = 10_000;

    private readonly Dictionary<string, KioskThrottleEntry> entries = [];
    private readonly Lock gate = new();

    /// <summary>
    /// Asks for one try and counts it at once, against every scope. Null while any of the scopes is locked out: the
    /// secret must not be checked, and nothing is counted.
    /// </summary>
    public KioskThrottleAttempt? TryBegin(IReadOnlyList<KioskThrottleScope> scopes, DateTimeOffset? nowOverride = null)
    {
        var now = nowOverride ?? DateTimeOffset.UtcNow;
        lock (gate)
        {
            if (scopes.Any(scope => IsLockedNow(scope, now)))
            {
                return null;
            }

            var attempt = new KioskThrottleAttempt(scopes);
            foreach (var scope in scopes)
            {
                Count(scope, attempt, now);
            }

            Prune(now);
            return attempt;
        }
    }

    /// <summary>
    /// The secret was right: the scopes a success clears start over, every other one gets back this one try.
    /// </summary>
    public void Succeeded(KioskThrottleAttempt attempt)
    {
        lock (gate)
        {
            foreach (var scope in attempt.Scopes)
            {
                if (scope.ClearedBySuccess)
                {
                    entries.Remove(scope.Key);
                }
                else
                {
                    GiveBack(scope, attempt);
                }
            }
        }
    }

    /// <summary>The try was no wrong secret: it no longer counts, and a lockout it started ends.</summary>
    public void GiveBack(KioskThrottleAttempt attempt)
    {
        lock (gate)
        {
            foreach (var scope in attempt.Scopes)
            {
                GiveBack(scope, attempt);
            }
        }
    }

    /// <summary>True while ANY of the scopes is locked out and the secret must not be checked.</summary>
    public bool IsLocked(IReadOnlyList<KioskThrottleScope> scopes, DateTimeOffset? nowOverride = null)
    {
        var now = nowOverride ?? DateTimeOffset.UtcNow;
        lock (gate)
        {
            return scopes.Any(scope => IsLockedNow(scope, now));
        }
    }

    /// <summary>True while this scope is locked out and must be refused without checking the secret.</summary>
    public bool IsLocked(KioskThrottleScope scope, DateTimeOffset? nowOverride = null) => IsLocked([scope], nowOverride);

    /// <summary>Records one failed attempt against every scope; like any try, not while one of them is locked out.</summary>
    public void RegisterFailure(IReadOnlyList<KioskThrottleScope> scopes, DateTimeOffset? nowOverride = null) =>
        TryBegin(scopes, nowOverride);

    /// <summary>Records a failed attempt, locking the scope out once its cap is reached.</summary>
    public void RegisterFailure(KioskThrottleScope scope, DateTimeOffset? nowOverride = null) => RegisterFailure([scope], nowOverride);

    /// <summary>Clears the counters after a success.</summary>
    public void Reset(IReadOnlyList<KioskThrottleScope> scopes)
    {
        lock (gate)
        {
            foreach (var scope in scopes)
            {
                entries.Remove(scope.Key);
            }
        }
    }

    /// <summary>
    /// The lockout for the <paramref name="bursts"/>-th consecutive burst: the scope's base lockout
    /// doubled once per burst, capped at <see cref="MaxLockout"/>.
    /// </summary>
    public static TimeSpan BackoffFor(KioskThrottleScope scope, int bursts)
    {
        // A flat scope never escalates: see PairingGuessScopes for why a scope keyed on something
        // the caller controls must not be able to lock anything out for half an hour.
        if (bursts <= 1 || scope.Flat)
        {
            return scope.BaseLockout;
        }

        // Cap the shift before it can overflow the multiplication; anything past this is clamped
        // to MaxLockout anyway.
        var shift = Math.Min(bursts - 1, 16);
        var scaled = scope.BaseLockout * Math.Pow(2, shift);
        return scaled > MaxLockout ? MaxLockout : scaled;
    }

    private bool IsLockedNow(KioskThrottleScope scope, DateTimeOffset now) =>
        entries.TryGetValue(scope.Key, out var entry) && entry.IsLocked(now);

    private void Count(KioskThrottleScope scope, KioskThrottleAttempt attempt, DateTimeOffset now)
    {
        if (!entries.TryGetValue(scope.Key, out var entry))
        {
            entries[scope.Key] = entry = new KioskThrottleEntry(scope);
        }

        entry.Count(attempt, now);
    }

    private void GiveBack(KioskThrottleScope scope, KioskThrottleAttempt attempt)
    {
        if (entries.TryGetValue(scope.Key, out var entry) && entry.GiveBack(attempt))
        {
            entries.Remove(scope.Key);
        }
    }

    private void Prune(DateTimeOffset now)
    {
        if (entries.Count <= PruneThreshold)
        {
            return;
        }

        foreach (var key in entries.Where(pair => pair.Value.IsForgotten(now)).Select(pair => pair.Key).ToList())
        {
            entries.Remove(key);
        }
    }
}
