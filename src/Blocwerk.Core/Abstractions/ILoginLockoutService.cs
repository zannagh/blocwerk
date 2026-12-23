namespace Blocwerk.Core.Abstractions;

/// <summary>
/// Per-user, persisted brute-force lockout shared by password and TOTP authentication. The counter and
/// lockout deadline live on the user row (not in a cookie), so they survive a cookie re-mint or a fresh
/// login flow: an attacker who knows the password can neither reset nor bypass the cap by clearing
/// client state. Policy: <see cref="Services.WrongTryLimit"/>, so many failures in a row lock the account for so long; the
/// window resets once the lockout passes. A finished sign-in resets it too: with a second factor on that takes the right
/// code, never the password alone.
/// </summary>
/// <remarks>
/// DoS tradeoff: because the counter is keyed by user, someone who knows a victim's username can lock
/// that victim out for 15 minutes by failing 5 times. That is accepted for this app's scale — the value
/// of stopping an online 6-digit/​password brute force outweighs the nuisance of a targeted lockout.
/// </remarks>
public interface ILoginLockoutService
{
    /// <summary>
    /// Counts one attempt BEFORE its password or code is compared, in one database statement, so attempts that arrive
    /// together cannot share a count. The attempt that reaches the threshold is still compared and sets the lockout. A
    /// lockout that has passed starts the count again. Callers fail generically, without comparing, on false.
    /// </summary>
    /// <returns>False while the user is locked out, or does not exist.</returns>
    Task<bool> TryCountAsync(Guid userId);

    /// <summary>
    /// Takes back the one count of an attempt that was no wrong try and does not clear the window: a right password with a
    /// second factor to follow, a code that was used before, the last recovery code while two-factor stays on, or an attempt
    /// that was not compared. Lifts the lockout if that attempt set it.
    /// </summary>
    Task GiveBackAsync(Guid userId);

    /// <summary>
    /// Clears the failure window (counter to 0, lockout deadline to null) after a successful password or
    /// TOTP authentication. No-op when the user does not exist.
    /// </summary>
    Task ResetAsync(Guid userId);
}
