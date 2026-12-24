// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.SecondFactor;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Authentication.Services;

/// <summary>
/// The checks of a username and password sign-in, shared by the web form (<c>/account/password</c> and
/// <c>/account/totp/verify</c>) and the companion app (<c>/api/device-link/password</c>), so both refuse and
/// count failures alike.
/// </summary>
/// <remarks>
/// <para>An unknown login, an account without a password, a wrong password and a locked account give the one
/// <see cref="PasswordCheckOutcome.Failed"/>. Each of them asks the lockout the same question and takes
/// the time of one password hash, so neither the answer nor its time tells which accounts exist. Only the write of the count
/// itself is an existing account's alone: 2 to 3 ms beside a hash of 40. One lockout holds too few tries to
/// measure that through the internet, but they come back after every wait: over many of them somebody patient could probably
/// tell that an account exists. Accepted for now: it takes long, locks the account and stands in the log. The same write for
/// an unknown name would close it; a fixed minimum time would slow everybody down.</para>
/// <para>The lockout (<see cref="ILoginLockoutService"/>) counts every try before it is compared, passwords and codes
/// alike. A right password clears it only when no second factor follows; with two-factor on it takes back its own count
/// and only a right code clears the rest, so knowing the password never resets the count of wrong codes.</para>
/// <para>A sign-in belongs to the password it began with: it passes only while the account's
/// <see cref="User.SessionsEndedAt"/> is the one read together with the password's hash.</para>
/// </remarks>
public sealed class PasswordCredentialCheck
{
    // A fixed hash so every miss spends the same PBKDF2 time as a real verify. Made once from the same hasher the real
    // hashes use, so its work factor follows theirs.
    private static string? dummyPasswordHash;

    private readonly IPasswordLoginService logins;
    private readonly IPasswordService passwords;
    private readonly ILoginLockoutService lockout;
    private readonly ITotpService totp;
    private readonly IDbContextFactory<BlocwerkDbContext> contexts;
    private readonly RecoveryCodeSignIn recoveryCodes;

    public PasswordCredentialCheck(
        IPasswordLoginService logins,
        IPasswordService passwords,
        ILoginLockoutService lockout,
        ITotpService totp,
        IDbContextFactory<BlocwerkDbContext> contexts,
        SecondFactorMail mail)
    {
        this.logins = logins;
        this.passwords = passwords;
        this.lockout = lockout;
        this.totp = totp;
        this.contexts = contexts;
        recoveryCodes = new RecoveryCodeSignIn(contexts, lockout, mail);
    }

    private string DummyPasswordHash => dummyPasswordHash ??= passwords.Hash("timing-equaliser-dummy");

    /// <summary>
    /// Checks <paramref name="password"/> for the account <paramref name="login"/> names, as <see cref="FindAccountAsync"/>
    /// finds it.
    /// </summary>
    public async Task<PasswordCheckResult> CheckPasswordAsync(string? login, string? password)
    {
        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrEmpty(password))
        {
            return new PasswordCheckResult(PasswordCheckOutcome.Failed);
        }

        return await CheckPasswordAsync(await FindAccountAsync(login), password);
    }

    /// <summary>
    /// Checks <paramref name="password"/> for an account already found with <see cref="FindAccountAsync"/> (null: none,
    /// which spends a hash and fails like a wrong password).
    /// </summary>
    public async Task<PasswordCheckResult> CheckPasswordAsync(User? user, string password)
    {
        // A suspended account fails like a wrong password, so the answer does not tell it apart. The try is counted for every
        // name, known or not, before anything is compared: nobody has the empty id, so that counts nothing.
        var known = user is { IsSuspended: false } && !string.IsNullOrEmpty(user.PasswordHash);
        if (!await lockout.TryCountAsync(known ? user!.Id : Guid.Empty))
        {
            // The same work as for a wrong password. A plain wait would not do: many tries at once queue for the processor,
            // waits do not, and that would show which names have an account.
            passwords.Verify(DummyPasswordHash, password);
            return new PasswordCheckResult(PasswordCheckOutcome.Failed);
        }

        if (!passwords.Verify(user!.PasswordHash!, password))
        {
            return new PasswordCheckResult(PasswordCheckOutcome.Failed);
        }

        // Comparing the hash takes its time; the account may have moved on meanwhile.
        if (await LoadLiveUserAsync(user.Id) is not { } now || !IsSameMoment(now.SessionsEndedAt, user.SessionsEndedAt))
        {
            await lockout.GiveBackAsync(user.Id);
            return new PasswordCheckResult(PasswordCheckOutcome.Failed);
        }

        if (now.TotpEnabled)
        {
            await lockout.GiveBackAsync(now.Id);
            return new PasswordCheckResult(PasswordCheckOutcome.TotpRequired, now);
        }

        await lockout.ResetAsync(now.Id);
        return new PasswordCheckResult(PasswordCheckOutcome.Passed, now);
    }

    /// <summary>
    /// The live account with a password that <paramref name="login"/> names: by its login username, or else by its
    /// confirmed e-mail address. Null for anything else.
    /// </summary>
    /// <remarks>
    /// The username wins where one person's username is another person's address. A username cannot be chosen with an
    /// <c>@</c>, so that takes a row from elsewhere, and its owner signs in with it already.
    /// </remarks>
    public async Task<User?> FindAccountAsync(string login)
    {
        var user = await logins.FindByLoginUsernameAsync(login);
        if (user is null && login.Contains('@', StringComparison.Ordinal))
        {
            user = await logins.FindByEmailAsync(login);
        }

        return string.IsNullOrEmpty(user?.PasswordHash) ? null : user;
    }

    /// <summary>
    /// Checks the second factor of <paramref name="userId"/>, whose password was proven moments ago. Re-reads the
    /// account, so one erased or locked in between does not pass; on success records the used time step and clears the
    /// lockout in one write. A recovery code goes its own way (<see cref="RecoveryCodeSignIn"/>).
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="code">The authenticator's code, or a recovery code.</param>
    /// <param name="sessionsEndedAt">The account's <see cref="User.SessionsEndedAt"/> in the password step.</param>
    /// <param name="switchOff">The person lost the authenticator: a recovery code also switches two-factor off.</param>
    public async Task<(TotpCheckOutcome Outcome, User? User)> CheckTotpAsync(
        Guid userId,
        string? code,
        DateTimeOffset? sessionsEndedAt,
        bool switchOff = false)
    {
        // The form of the code decides first: a stored secret that cannot be read must not stop a recovery code.
        if (RecoveryCodeFormat.Read(code) is { } recoveryCode)
        {
            return await recoveryCodes.CheckAsync(userId, recoveryCode, sessionsEndedAt, switchOff);
        }

        // Whoever has lost the authenticator has no code from it, so with the tick six digits are a mistake as well.
        if (switchOff || RecoveryCodeFormat.ReadAuthenticator(code) is not { } digits)
        {
            return (TotpCheckOutcome.Malformed, null);
        }

        var user = await LoadLiveUserAsync(userId);
        if (user is null || !IsSameMoment(user.SessionsEndedAt, sessionsEndedAt) || !user.TotpEnabled || string.IsNullOrEmpty(user.TotpSecretProtected))
        {
            return (TotpCheckOutcome.Refused, null);
        }

        string secret;
        try
        {
            secret = totp.Unprotect(user.TotpSecretProtected);
        }
        catch (Exception)
        {
            return (TotpCheckOutcome.Refused, null);
        }

        if (!await lockout.TryCountAsync(userId))
        {
            return (TotpCheckOutcome.Refused, null);
        }

        if (!totp.Verify(secret, digits, out var matchedStep))
        {
            return (TotpCheckOutcome.WrongCode, null);
        }

        // A still-valid code whose step was already used (or is older than the last used one) is a replay.
        if (await UseUpAsync(user, matchedStep))
        {
            return (TotpCheckOutcome.Passed, user);
        }

        // It was right once, so it is no wrong try; the wrong ones before it stay counted.
        await lockout.GiveBackAsync(userId);
        return (TotpCheckOutcome.Replayed, null);
    }

    // To the millisecond, which is what the web's pending cookie carries.
    internal static bool IsSameMoment(DateTimeOffset? one, DateTimeOffset? other) =>
        one?.ToUnixTimeMilliseconds() == other?.ToUnixTimeMilliseconds();

    // Erased accounts are filtered out: the two steps can be separate requests, and an account erased in between must
    // not finish signing in.
    private async Task<User?> LoadLiveUserAsync(Guid userId)
    {
        await using var db = await contexts.CreateDbContextAsync();
        return await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId && u.DeletedAt == null && u.SuspendedAt == null);
    }

    // The check and the write are one statement: the same code sent twice at once signs in once.
    private async Task<bool> UseUpAsync(User user, long matchedStep)
    {
        await using var db = await contexts.CreateDbContextAsync();
        return await AuthenticatorCodeUse.Unused(db, user.Id, user.TotpSecretProtected, matchedStep)
            .ExecuteUpdateAsync(s => s
                .SetProperty(u => u.TotpLastUsedStep, matchedStep)
                .SetProperty(u => u.FailedAuthCount, 0)
                .SetProperty(u => u.LockoutUntil, (DateTimeOffset?)null)) == 1;
    }
}
