// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>The codes sent by mail to reset an account's password.</summary>
public static class OpenResetCodes
{
    /// <summary>Uses up what was sent and not entered: such a code belongs to the password and the address it was asked for.</summary>
    /// <param name="db">A context.</param>
    /// <param name="userId">The account.</param>
    /// <param name="now">The time.</param>
    /// <returns>When done.</returns>
    public static Task UseUpAsync(BlocwerkDbContext db, Guid userId, DateTimeOffset now) =>
        db.EmailVerificationCodes
            .Where(c => c.UserId == userId && c.Purpose == EmailVerificationPurpose.PasswordReset && c.ConsumedUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.ConsumedUtc, (DateTimeOffset?)now));
}
