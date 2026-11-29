// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Authentication.Apple;

/// <summary>
/// Whether a linked Apple ID may open a web session, or pass the web step-up, for its account.
/// </summary>
/// <remarks>
/// A link made in the app proves only that somebody held a fresh device key of the account. On the web it counts once
/// the owner confirmed it with another sign-in of the account (<see cref="ConfirmAsync"/>). Trusted without that: a
/// link made on the web, the Apple ID the account was made with, and the Apple ID of an account that has no other way
/// in, since there is nothing stronger to ask for.
/// </remarks>
public sealed class AppleWebTrust(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ILogger<AppleWebTrust> logger,
    TimeProvider? clock = null)
{
    private TimeProvider Clock => clock ?? TimeProvider.System;

    /// <summary>True when <paramref name="subject"/> is linked to <paramref name="userId"/> and counts on the web.</summary>
    public async Task<bool> IsTrustedAsync(Guid userId, string subject, CancellationToken ct = default)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = Guid.Empty;
        var link = await db.AppleLinks.AsNoTracking().FirstOrDefaultAsync(l => l.UserId == userId && l.Subject == subject, ct);
        if (link is null)
        {
            return false;
        }

        if (link.LinkedOnWeb || link.WebConfirmedAt is not null)
        {
            return true;
        }

        var user = await db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Identifier, u.PasswordHash })
            .FirstOrDefaultAsync(ct);
        if (user is null)
        {
            return false;
        }

        return IsOrigin(user.Identifier, subject)
            || !await HasOtherWayInAsync(db, userId, user.Identifier, user.PasswordHash, ct);
    }

    /// <summary>
    /// Marks the link of <paramref name="subject"/> to <paramref name="userId"/> confirmed on the web. False when that
    /// Apple ID is no longer linked to that account.
    /// </summary>
    public async Task<bool> ConfirmAsync(Guid userId, string subject, CancellationToken ct = default)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = Guid.Empty;
        var link = await db.AppleLinks.FirstOrDefaultAsync(l => l.UserId == userId && l.Subject == subject, ct);
        if (link is null)
        {
            return false;
        }

        if (link.WebConfirmedAt is null)
        {
            link.WebConfirmedAt = Clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Apple ID of user {UserId} confirmed on the web", userId);
        }

        return true;
    }

    /// <summary>
    /// The link of <paramref name="subject"/> to <paramref name="userId"/> while it still waits for confirmation on the
    /// web; null when it counts already or is gone.
    /// </summary>
    public async Task<AppleLink?> FindUnconfirmedAsync(Guid userId, string subject, CancellationToken ct = default)
    {
        if (await IsTrustedAsync(userId, subject, ct))
        {
            return null;
        }

        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = Guid.Empty;
        return await db.AppleLinks.AsNoTracking().FirstOrDefaultAsync(l => l.UserId == userId && l.Subject == subject, ct);
    }

    /// <summary>
    /// Removes the link of <paramref name="subject"/> to <paramref name="userId"/> while it still waits for confirmation,
    /// the owner's answer that they did not link it. False when there is no such unconfirmed link.
    /// </summary>
    public async Task<bool> RemoveUnconfirmedAsync(Guid userId, string subject, CancellationToken ct = default)
    {
        if (await FindUnconfirmedAsync(userId, subject, ct) is null)
        {
            return false;
        }

        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = Guid.Empty;
        var link = await db.AppleLinks.FirstOrDefaultAsync(l => l.UserId == userId && l.Subject == subject, ct);
        if (link is null)
        {
            return false;
        }

        db.AppleLinks.Remove(link);
        await db.SaveChangesAsync(ct);
        logger.LogWarning("Apple ID of user {UserId} removed by its owner before confirmation on the web", userId);
        return true;
    }

    /// <summary>The Apple ID a web Sign in with Apple made the account with: its identifier ends in <c>__{sub}</c>.</summary>
    private static bool IsOrigin(string identifier, string subject) =>
        identifier.EndsWith("__" + subject, StringComparison.Ordinal);

    /// <summary>
    /// A password, a provider identity, or a pre-UserIdentities account's provider subject (the <c>__{sub}</c> suffix of
    /// its identifier, which the login still resolves).
    /// </summary>
    private static async Task<bool> HasOtherWayInAsync(
        BlocwerkDbContext db,
        Guid userId,
        string identifier,
        string? passwordHash,
        CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(passwordHash) || identifier.Contains("__", StringComparison.Ordinal))
        {
            return true;
        }

        return await db.UserIdentities.AnyAsync(i => i.UserId == userId, ct);
    }
}
