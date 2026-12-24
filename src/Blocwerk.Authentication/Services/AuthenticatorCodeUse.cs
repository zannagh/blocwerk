// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Authentication.Services;

/// <summary>An authenticator code works once, whatever it is used for.</summary>
internal static class AuthenticatorCodeUse
{
    /// <summary>
    /// The account's row, but only while the code of <paramref name="step"/> is unused. Whoever accepts a code writes the
    /// step through this in one statement and needs exactly one row: of two requests with the same code one gets none.
    /// </summary>
    /// <param name="db">The context.</param>
    /// <param name="userId">The account.</param>
    /// <param name="secretProtected">The stored secret the code was checked against.</param>
    /// <param name="step">The time step the code matched.</param>
    /// <returns>The row to update.</returns>
    public static IQueryable<User> Unused(BlocwerkDbContext db, Guid userId, string? secretProtected, long step) =>
        db.Users.Where(u => u.Id == userId && u.TotpEnabled && u.TotpSecretProtected == secretProtected
                            && (u.TotpLastUsedStep == null || u.TotpLastUsedStep < step));
}
