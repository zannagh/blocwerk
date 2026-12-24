// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.AppleSignIn;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.SecondFactor;

/// <summary>
/// The writes of an account's second factor and its recovery codes. Every method runs in the caller's transaction, after
/// <see cref="LockAsync"/>: making codes, using one, switching on and switching off take turns on the account's row.
/// </summary>
public static class SecondFactorRows
{
    /// <summary>Waits for the account's row and keeps it until the transaction ends, then reads it.</summary>
    /// <param name="db">The context, inside a transaction.</param>
    /// <param name="userId">The account.</param>
    /// <returns>The account as it is now, or null when it is gone.</returns>
    public static async Task<User?> LockAsync(BlocwerkDbContext db, Guid userId)
    {
        if (db.Database.IsNpgsql())
        {
            // Not FOR UPDATE: that also stops every new row that names the account, and the deletion holds this to its end.
            await db.Database.ExecuteSqlRawAsync("SELECT 1 FROM \"Users\" WHERE \"Id\" = {0} FOR NO KEY UPDATE", userId);
        }

        return await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId && u.DeletedAt == null);
    }

    /// <summary>Drops the account's codes and makes ten new ones.</summary>
    /// <param name="db">The context.</param>
    /// <param name="userId">The account.</param>
    /// <returns>The new codes as they are printed; they are stored nowhere.</returns>
    public static async Task<IReadOnlyList<string>> ReplaceCodesAsync(BlocwerkDbContext db, Guid userId)
    {
        await db.RecoveryCodes.Where(c => c.UserId == userId).ExecuteDeleteAsync();
        var codes = Enumerable.Range(0, RecoveryCodeFormat.Count).Select(_ => RecoveryCodeFormat.New()).ToList();
        db.RecoveryCodes.AddRange(codes.Select(code => new RecoveryCode
        {
            UserId = userId,
            CodeHash = RecoveryCodeFormat.Hash(userId, RecoveryCodeFormat.Read(code)!),
        }));
        await db.SaveChangesAsync();
        return codes;
    }

    /// <summary>Whether the account has this code; it stays.</summary>
    /// <param name="db">The context.</param>
    /// <param name="userId">The account.</param>
    /// <param name="code">The code as <see cref="RecoveryCodeFormat.Read"/> gives it.</param>
    /// <returns>True when it is one of the account's.</returns>
    public static Task<bool> HasCodeAsync(BlocwerkDbContext db, Guid userId, string code)
    {
        var hash = RecoveryCodeFormat.Hash(userId, code);
        return db.RecoveryCodes.AnyAsync(c => c.UserId == userId && c.CodeHash == hash);
    }

    /// <summary>Uses a code up.</summary>
    /// <param name="db">The context.</param>
    /// <param name="userId">The account.</param>
    /// <param name="code">The code as <see cref="RecoveryCodeFormat.Read"/> gives it.</param>
    /// <returns>True when it was there: exactly one row is gone.</returns>
    public static async Task<bool> UseCodeAsync(BlocwerkDbContext db, Guid userId, string code)
    {
        var hash = RecoveryCodeFormat.Hash(userId, code);
        return await db.RecoveryCodes.Where(c => c.UserId == userId && c.CodeHash == hash).ExecuteDeleteAsync() == 1;
    }

    /// <summary>
    /// Switches two-factor off: the secret, every recovery code and an Apple ID linked later go together. Also the way for
    /// whoever does it for somebody else.
    /// </summary>
    /// <param name="db">The context.</param>
    /// <param name="userId">The account.</param>
    /// <param name="now">The time it happened.</param>
    /// <param name="how">What the owner reads about it later.</param>
    /// <returns>A task that ends when it is written; the caller commits.</returns>
    public static async Task SwitchOffAsync(
        BlocwerkDbContext db,
        Guid userId,
        DateTimeOffset now,
        SecondFactorEvent how = SecondFactorEvent.SwitchedOff)
    {
        await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s
            .SetProperty(u => u.TotpSecretProtected, (string?)null)
            .SetProperty(u => u.TotpEnabled, false)
            .SetProperty(u => u.TotpLastUsedStep, (long?)null));
        await db.RecoveryCodes.Where(c => c.UserId == userId).ExecuteDeleteAsync();
        await AppleLinkReset.StageAsync(db, userId);
        await db.SaveChangesAsync();
        await NoteAsync(db, userId, how, now);
    }

    /// <summary>Remembers what happened, for the owner's next visit.</summary>
    /// <param name="db">The context.</param>
    /// <param name="userId">The account.</param>
    /// <param name="what">What happened.</param>
    /// <param name="now">When.</param>
    /// <returns>A task that ends when it is written.</returns>
    public static Task NoteAsync(BlocwerkDbContext db, Guid userId, SecondFactorEvent what, DateTimeOffset now) =>
        db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s
            .SetProperty(u => u.SecondFactorEvent, what)
            .SetProperty(u => u.SecondFactorEventAt, now));
}
