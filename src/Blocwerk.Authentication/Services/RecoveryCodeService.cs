// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.SecondFactor;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Authentication.Services;

/// <summary>The signed-in person's recovery codes: how many are left, and ten new ones.</summary>
public sealed class RecoveryCodeService(
    ICurrentUserService currentUser,
    IAccountReauthService reauth,
    IDbContextFactory<BlocwerkDbContext> contexts,
    SecondFactorMail mail,
    IKioskContext? kiosk = null,
    IApiKeySessionContext? apiKeySession = null)
{
    /// <summary>How many codes still work. Only the number, so the app's key may ask too.</summary>
    /// <returns>The number; 0 without two-factor.</returns>
    public async Task<int> CountAsync()
    {
        var user = await currentUser.GetCurrentUserAsync();
        await using var db = await contexts.CreateDbContextAsync();
        return await db.RecoveryCodes.CountAsync(c => c.UserId == user.Id);
    }

    /// <summary>What the profile and the page after signing in say about two-factor. Read each time, not from the page's user.</summary>
    /// <returns>The status, or null when the account is gone.</returns>
    public async Task<SecondFactorStatus?> StatusAsync()
    {
        var user = await currentUser.GetCurrentUserAsync();
        await using var db = await contexts.CreateDbContextAsync();
        return await SecondFactorStatus.ReadAsync(db, user.Id);
    }

    /// <summary>
    /// Makes ten new codes; the old ones stop working in the same step. Asks for the password and an authenticator's code
    /// that was not used yet. A recovery code is not enough: new ones are as good as the second factor.
    /// </summary>
    /// <param name="password">The account's password.</param>
    /// <param name="code">The authenticator's code.</param>
    /// <returns>The codes, to be shown once; null when the password or the code is wrong.</returns>
    public async Task<IReadOnlyList<string>?> MakeAsync(string? password, string? code)
    {
        OwnDeviceGuard.Ensure(kiosk, apiKeySession, "Recovery codes can't be made from a kiosk device.");
        var user = await currentUser.GetCurrentUserAsync();
        User? owner = null;
        IReadOnlyList<string>? codes = null;
        var proven = await reauth.VerifyAsync(password, code, async (db, codeUsed) =>
        {
            // Without two-factor only the password was asked for. It may have been switched on since, so what the account
            // says now is no answer: only a code that was really used up is.
            if (!codeUsed || (owner = await SecondFactorRows.LockAsync(db, user.Id)) is null)
            {
                throw new UserFacingException("Two-factor authentication is off. Switch it on first.");
            }

            codes = await SecondFactorRows.ReplaceCodesAsync(db, user.Id);
            await SecondFactorRows.NoteAsync(db, user.Id, SecondFactorEvent.NewCodes, DateTimeOffset.UtcNow);
        });
        if (!proven || codes is null || owner is null)
        {
            return null;
        }

        currentUser.InvalidateCache();

        // To the address as it is now: the page's own user is as old as the page.
        mail.Tell(owner, SecondFactorEvent.NewCodes, codes.Count);
        return codes;
    }
}
