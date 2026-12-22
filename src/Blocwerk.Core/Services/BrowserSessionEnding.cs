// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>What ending all browser sessions of an account means, whoever asks for it: the button or a new password.</summary>
internal static class BrowserSessionEnding
{
    /// <summary>
    /// Deletes what keeps a browser signed in or notified. Call it inside the transaction that also stores
    /// <see cref="User.SessionsEndedAt"/>, and <see cref="IAccountSessionStates.Forget"/> after its commit.
    /// </summary>
    /// <param name="db">A context with an open transaction.</param>
    /// <param name="user">The account.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>When deleted.</returns>
    public static async Task EraseAsync(BlocwerkDbContext db, User user, CancellationToken ct = default)
    {
        var tokens = await AccountDeletionService.ResolveRefreshTokenOwnershipAsync(db, user, ct);
        await AccountDeletionService.EraseRefreshTokensAsync(db, tokens, ct);
        await db.PushSubscriptions.Where(s => s.UserId == user.Id).ExecuteDeleteAsync(ct);
    }

    /// <summary>Now, in milliseconds as a session's own start: one that began in this very millisecond counts as ended.</summary>
    /// <param name="clock">The time.</param>
    /// <returns>The moment to store.</returns>
    public static DateTimeOffset Moment(TimeProvider clock) =>
        DateTimeOffset.FromUnixTimeMilliseconds(clock.GetUtcNow().ToUnixTimeMilliseconds());
}
