// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <inheritdoc />
public sealed class SignOutEverywhereService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    IAccountSessionStates states,
    IKioskContext kiosk,
    IApiKeySessionContext apiKeySession,
    TimeProvider clock,
    ILogger<SignOutEverywhereService> logger) : ISignOutEverywhereService
{
    /// <inheritdoc />
    public async Task EndAllAsync(CancellationToken ct = default)
    {
        KioskGuard.EnsureNotKiosk(kiosk, "Signing out everywhere");
        ApiKeySessionGuard.EnsureNotApiKeySession(apiKeySession);
        var userId = (await currentUser.GetCurrentUserAsync()).Id;

        await using var db = await contexts.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == userId, ct);
        var tokens = await AccountDeletionService.ResolveRefreshTokenOwnershipAsync(db, user, ct);
        await AccountDeletionService.EraseRefreshTokensAsync(db, tokens, ct);
        await db.PushSubscriptions.Where(s => s.UserId == userId).ExecuteDeleteAsync(ct);

        // Milliseconds, as a session's own start: one that began in this very millisecond counts as ended.
        var now = DateTimeOffset.FromUnixTimeMilliseconds(clock.GetUtcNow().ToUnixTimeMilliseconds());
        await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s.SetProperty(u => u.SessionsEndedAt, now), ct);
        await transaction.CommitAsync(ct);

        states.Forget(userId);
        logger.LogInformation("User {UserId} ended all their browser sessions", userId);
    }
}
