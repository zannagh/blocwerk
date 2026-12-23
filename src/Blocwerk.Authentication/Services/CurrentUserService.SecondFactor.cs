// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.AppleSignIn;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.SecondFactor;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Authentication.Services;

/// <summary>Two-factor on and off. Both take turns with whatever else touches the recovery codes (<see cref="SecondFactorRows"/>).</summary>
public partial class CurrentUserService
{
    public async Task<IReadOnlyList<string>?> ConfirmTotpAsync(string code)
    {
        EnsureNotKiosk("Enrolling a second factor");

        var user = await GetCurrentUserAsync();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
        var dbUser = await dbContext.Users.AsNoTracking().FirstAsync(u => u.Id == user.Id);

        if (dbUser.TotpEnabled)
        {
            InvalidateCache();
            throw new TotpAlreadyOnException();
        }

        var pending = dbUser.TotpSecretProtected;
        if (ReadSecret(pending) is not { } secret || !_totpService.Verify(secret, code, out var step))
        {
            return null;
        }

        // Only the secret whose code was just checked is switched on, not one that another page stored meanwhile.
        await using var transaction = await dbContext.Database.BeginTransactionAsync();
        var switchedOn = await dbContext.Users.Where(u => u.Id == user.Id && !u.TotpEnabled && u.TotpSecretProtected == pending)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.TotpEnabled, true).SetProperty(u => u.TotpLastUsedStep, step));
        if (switchedOn == 0)
        {
            return null;
        }

        await AppleLinkReset.StageAsync(dbContext, user.Id);
        var codes = await SecondFactorRows.ReplaceCodesAsync(dbContext, user.Id);
        await SecondFactorRows.NoteAsync(dbContext, user.Id, SecondFactorEvent.SwitchedOn, DateTimeOffset.UtcNow);
        await transaction.CommitAsync();

        InvalidateCache();
        _secondFactorMail?.Tell(dbUser, SecondFactorEvent.SwitchedOn, codes.Count);
        return codes;
    }

    public async Task<bool> DisableTotpAsync(string code, string? password = null)
    {
        EnsureNotKiosk("Disabling the second factor");

        // Step-up re-auth: a code is required to turn 2FA off, so a hijacked session cannot strip the second factor.
        // Refuse (without change) when it isn't actually on.
        var user = await GetCurrentUserAsync();
        if (await GetUserByIdAsync(user.Id) is not { TotpEnabled: true } dbUser)
        {
            return false;
        }

        // The form of the code decides, before the secret is read: after a lost key ring the recovery codes still work.
        var recoveryCode = RecoveryCodeFormat.Read(code);
        var digits = RecoveryCodeFormat.ReadAuthenticator(code);
        if (recoveryCode is null && digits is null)
        {
            throw new MalformedCodeException();
        }

        CountTry(user.Id, AccountProof.TotpOff);
        var switchedOff = recoveryCode is not null
            ? await SwitchOffWithRecoveryCodeAsync(user.Id, recoveryCode, password)
            : await SwitchOffWithAuthenticatorAsync(dbUser, digits!);
        if (!switchedOff)
        {
            return false;
        }

        _throttle.Reset(user.Id, AccountProof.TotpOff);
        InvalidateCache();
        _secondFactorMail?.Tell(dbUser, SecondFactorEvent.SwitchedOff, codesLeft: 0);
        return true;
    }

    private async Task<bool> SwitchOffWithAuthenticatorAsync(User user, string digits)
    {
        if (ReadSecret(user.TotpSecretProtected) is not { } secret || !_totpService.Verify(secret, digits, out var step))
        {
            return false;
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
        await using var transaction = await dbContext.Database.BeginTransactionAsync();
        if (await AuthenticatorCodeUse.Unused(dbContext, user.Id, user.TotpSecretProtected, step)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.TotpLastUsedStep, step)) == 0)
        {
            _throttle.GiveBack(user.Id, AccountProof.TotpOff);
            throw new UsedAuthenticatorCodeException();
        }

        await SecondFactorRows.SwitchOffAsync(dbContext, user.Id, DateTimeOffset.UtcNow);
        await transaction.CommitAsync();
        return true;
    }

    // A recovery code may lie on the desk next to the open browser, so the password is asked for too. Both are one try with
    // one answer: it never tells which of the two was wrong.
    private async Task<bool> SwitchOffWithRecoveryCodeAsync(Guid userId, string recoveryCode, string? password)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
        await using var transaction = await dbContext.Database.BeginTransactionAsync();
        if (await SecondFactorRows.LockAsync(dbContext, userId) is not { TotpEnabled: true } account)
        {
            return false;
        }

        // Against the locked row, so a password changed a moment ago no longer counts.
        var passwordOk = _passwordLoginService.IsPassword(account, password);
        if (!await SecondFactorRows.HasCodeAsync(dbContext, userId, recoveryCode) || !passwordOk)
        {
            return false;
        }

        await SecondFactorRows.SwitchOffAsync(dbContext, userId, DateTimeOffset.UtcNow);
        await transaction.CommitAsync();
        return true;
    }

    private string? ReadSecret(string? secretProtected)
    {
        if (string.IsNullOrEmpty(secretProtected))
        {
            return null;
        }

        try
        {
            return _totpService.Unprotect(secretProtected);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
