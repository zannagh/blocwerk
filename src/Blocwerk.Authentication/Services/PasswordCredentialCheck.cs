// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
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
/// <see cref="PasswordCheckOutcome.Failed"/>, and each of them spends one password hash, so neither the answer nor its
/// time tells which accounts exist.</para>
/// <para>The lockout (<see cref="ILoginLockoutService"/>) is checked before the password and counts wrong passwords and
/// wrong codes alike. A right password clears it only when no second factor follows; with two-factor on, only a right
/// code clears it, so knowing the password never resets the count of wrong codes.</para>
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

    public PasswordCredentialCheck(
        IPasswordLoginService logins,
        IPasswordService passwords,
        ILoginLockoutService lockout,
        ITotpService totp,
        IDbContextFactory<BlocwerkDbContext> contexts)
    {
        this.logins = logins;
        this.passwords = passwords;
        this.lockout = lockout;
        this.totp = totp;
        this.contexts = contexts;
    }

    private string DummyPasswordHash => dummyPasswordHash ??= passwords.Hash("timing-equaliser-dummy");

    /// <summary>
    /// Checks <paramref name="password"/> for the account <paramref name="login"/> names: its login username, or, with
    /// <paramref name="allowEmail"/>, its confirmed e-mail address (a username never contains <c>@</c>).
    /// </summary>
    public async Task<PasswordCheckResult> CheckPasswordAsync(string? login, string? password, bool allowEmail = false)
    {
        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrEmpty(password))
        {
            return new PasswordCheckResult(PasswordCheckOutcome.Failed);
        }

        return await CheckPasswordAsync(await FindAccountAsync(login, allowEmail), password);
    }

    /// <summary>
    /// Checks <paramref name="password"/> for an account already found with <see cref="FindAccountAsync"/> (null: none,
    /// which spends a hash and fails like a wrong password).
    /// </summary>
    public async Task<PasswordCheckResult> CheckPasswordAsync(User? user, string password)
    {
        // A suspended account fails like a wrong password, so the answer does not tell it apart.
        if (user is null || user.IsSuspended || string.IsNullOrEmpty(user.PasswordHash) || await lockout.IsLockedAsync(user.Id))
        {
            passwords.Verify(DummyPasswordHash, password);
            return new PasswordCheckResult(PasswordCheckOutcome.Failed);
        }

        if (!passwords.Verify(user.PasswordHash, password))
        {
            await lockout.RegisterFailureAsync(user.Id);
            return new PasswordCheckResult(PasswordCheckOutcome.Failed);
        }

        // Comparing the hash takes its time; the account may have moved on meanwhile.
        if (await LoadLiveUserAsync(user.Id) is not { } now || !IsSameMoment(now.SessionsEndedAt, user.SessionsEndedAt))
        {
            return new PasswordCheckResult(PasswordCheckOutcome.Failed);
        }

        if (user.TotpEnabled)
        {
            return new PasswordCheckResult(PasswordCheckOutcome.TotpRequired, user);
        }

        await lockout.ResetAsync(user.Id);
        return new PasswordCheckResult(PasswordCheckOutcome.Passed, user);
    }

    /// <summary>
    /// The live account with a password that <paramref name="login"/> names: by login username, or, with
    /// <paramref name="allowEmail"/> and an <c>@</c>, by confirmed e-mail address. Null for anything else.
    /// </summary>
    public async Task<User?> FindAccountAsync(string login, bool allowEmail = false)
    {
        var user = allowEmail && login.Contains('@', StringComparison.Ordinal)
            ? await logins.FindByEmailAsync(login)
            : await logins.FindByLoginUsernameAsync(login);
        return string.IsNullOrEmpty(user?.PasswordHash) ? null : user;
    }

    /// <summary>
    /// Checks the second factor of <paramref name="userId"/>, whose password was proven moments ago. Re-reads the
    /// account, so one erased or locked in between does not pass; on success records the used time step and clears the
    /// lockout in one write.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="code">The code.</param>
    /// <param name="sessionsEndedAt">The account's <see cref="User.SessionsEndedAt"/> in the password step.</param>
    public async Task<(TotpCheckOutcome Outcome, User? User)> CheckTotpAsync(Guid userId, string? code, DateTimeOffset? sessionsEndedAt)
    {
        var user = await LoadLiveUserAsync(userId);
        if (user is null || !IsSameMoment(user.SessionsEndedAt, sessionsEndedAt) || !user.TotpEnabled || string.IsNullOrEmpty(user.TotpSecretProtected)
            || await lockout.IsLockedAsync(userId))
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

        if (!totp.Verify(secret, code ?? string.Empty, out var matchedStep))
        {
            await lockout.RegisterFailureAsync(userId);
            return (TotpCheckOutcome.WrongCode, null);
        }

        // A still-valid code whose step was already used (or is older than the last used one) is a replay.
        if (user.TotpLastUsedStep is { } lastStep && matchedStep <= lastStep)
        {
            await lockout.RegisterFailureAsync(userId);
            return (TotpCheckOutcome.Replayed, null);
        }

        await RecordTotpSuccessAsync(userId, matchedStep);
        return (TotpCheckOutcome.Passed, user);
    }

    // To the millisecond, which is what the web's pending cookie carries.
    private static bool IsSameMoment(DateTimeOffset? one, DateTimeOffset? other) =>
        one?.ToUnixTimeMilliseconds() == other?.ToUnixTimeMilliseconds();

    // Erased accounts are filtered out: the two steps can be separate requests, and an account erased in between must
    // not finish signing in.
    private async Task<User?> LoadLiveUserAsync(Guid userId)
    {
        await using var db = await contexts.CreateDbContextAsync();
        return await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId && u.DeletedAt == null && u.SuspendedAt == null);
    }

    private async Task RecordTotpSuccessAsync(Guid userId, long matchedStep)
    {
        await using var db = await contexts.CreateDbContextAsync();
        var dbUser = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (dbUser is null)
        {
            return;
        }

        dbUser.TotpLastUsedStep = matchedStep;
        dbUser.FailedAuthCount = 0;
        dbUser.LockoutUntil = null;
        await db.SaveChangesAsync();
    }
}
