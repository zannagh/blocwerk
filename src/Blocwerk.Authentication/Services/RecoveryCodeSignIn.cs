// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.SecondFactor;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Authentication.Services;

/// <summary>
/// The second step of signing in, with a recovery code. Everything is asked again under the account's row lock, and only a
/// success uses the code up. Every try counts in the sign-in's one lockout before anything is compared.
/// </summary>
internal sealed class RecoveryCodeSignIn(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ILoginLockoutService lockout,
    SecondFactorMail mail)
{
    /// <summary>Checks the code and uses it up.</summary>
    /// <param name="userId">The account, whose password was proven moments ago.</param>
    /// <param name="code">The code as <see cref="RecoveryCodeFormat.Read"/> gives it.</param>
    /// <param name="sessionsEndedAt">The account's <see cref="User.SessionsEndedAt"/> in the password step.</param>
    /// <param name="switchOff">Whether the person lost the authenticator: two-factor goes off in the same step.</param>
    /// <returns>What came of it, and the account when it may sign in.</returns>
    public async Task<(TotpCheckOutcome Outcome, User? User)> CheckAsync(
        Guid userId,
        string code,
        DateTimeOffset? sessionsEndedAt,
        bool switchOff)
    {
        // Before the transaction, and given back after it: the count is written on a connection of its own, which would
        // wait for the row that the transaction holds.
        if (!await lockout.TryCountAsync(userId))
        {
            return (TotpCheckOutcome.Refused, null);
        }

        var (outcome, user, left) = await UseAsync(userId, code, sessionsEndedAt, switchOff);
        if (outcome is TotpCheckOutcome.Refused or TotpCheckOutcome.LastRecoveryCode)
        {
            // Not compared, or right: no wrong try. The wrong ones before it stay counted.
            await lockout.GiveBackAsync(userId);
        }

        if (outcome != TotpCheckOutcome.Passed || user is null)
        {
            return (outcome, null);
        }

        mail.Tell(user, switchOff ? SecondFactorEvent.SwitchedOffAtSignIn : SecondFactorEvent.RecoveryCodeUsed, left);
        return (outcome, user);
    }

    private async Task<(TotpCheckOutcome Outcome, User? User, int Left)> UseAsync(
        Guid userId,
        string code,
        DateTimeOffset? sessionsEndedAt,
        bool switchOff)
    {
        var now = DateTimeOffset.UtcNow;
        await using var db = await contexts.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var user = await SecondFactorRows.LockAsync(db, userId);

        // Not the lockout: this try was let through, and as the fifth it has set the lockout itself.
        if (user is null || user.IsSuspended || !user.TotpEnabled
            || !PasswordCredentialCheck.IsSameMoment(user.SessionsEndedAt, sessionsEndedAt))
        {
            return (TotpCheckOutcome.Refused, null, 0);
        }

        if (!await SecondFactorRows.HasCodeAsync(db, userId, code))
        {
            return (TotpCheckOutcome.WrongCode, null, 0);
        }

        // Counted under the lock, so two browsers cannot use up the last two codes between them.
        var left = await db.RecoveryCodes.CountAsync(c => c.UserId == userId) - 1;
        if (left == 0 && !switchOff)
        {
            return (TotpCheckOutcome.LastRecoveryCode, null, 0);
        }

        if (!await SecondFactorRows.UseCodeAsync(db, userId, code))
        {
            return (TotpCheckOutcome.WrongCode, null, 0);
        }

        await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s
            .SetProperty(u => u.FailedAuthCount, 0)
            .SetProperty(u => u.LockoutUntil, (DateTimeOffset?)null));
        await (switchOff
            ? SecondFactorRows.SwitchOffAsync(db, userId, now, SecondFactorEvent.SwitchedOffAtSignIn)
            : SecondFactorRows.NoteAsync(db, userId, SecondFactorEvent.RecoveryCodeUsed, now));
        await transaction.CommitAsync();
        return (TotpCheckOutcome.Passed, user, left);
    }
}
