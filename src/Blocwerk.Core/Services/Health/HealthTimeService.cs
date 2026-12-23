// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.Health;

/// <inheritdoc cref="IHealthTimeService"/>
/// <remarks>
/// Every write takes the caller's user row first, inside its transaction. That serializes one person's Health writes, so
/// a send running beside an opt-out cannot store times after they were deleted.
/// </remarks>
public sealed partial class HealthTimeService : IHealthTimeService
{
    private readonly IDbContextFactory<BlocwerkDbContext> dbContextFactory;
    private readonly ICurrentUserService currentUser;
    private readonly TimeProvider clock;
    private readonly IKioskContext? kiosk;
    private readonly IApiKeySessionContext? apiKeySession;

    public HealthTimeService(
        IDbContextFactory<BlocwerkDbContext> dbContextFactory,
        ICurrentUserService currentUser,
        TimeProvider? clock = null,
        IKioskContext? kiosk = null,
        IApiKeySessionContext? apiKeySession = null)
    {
        this.kiosk = kiosk;
        this.apiKeySession = apiKeySession;
        this.dbContextFactory = dbContextFactory;
        this.currentUser = currentUser;
        this.clock = clock ?? TimeProvider.System;
    }

    public async Task<DateTimeOffset?> GetOptInAsync(CancellationToken ct = default)
    {
        var (db, userId) = await OpenAsync();
        await using (db)
        {
            return await ReadOptInAsync(db, userId, ct);
        }
    }

    public async Task<DateTimeOffset?> SetOptInAsync(bool enabled, CancellationToken ct = default)
    {
        var (db, userId) = await OpenAsync();
        await using (db)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var user = db.Users.Where(u => u.Id == userId);
            if (enabled)
            {
                DateTimeOffset? now = clock.GetUtcNow();
                await user.ExecuteUpdateAsync(s => s.SetProperty(u => u.HealthSyncSince, u => u.HealthSyncSince ?? now), ct);
            }
            else
            {
                await user.ExecuteUpdateAsync(
                    s => s.SetProperty(u => u.HealthSyncSince, (DateTimeOffset?)null)
                        .SetProperty(u => u.HealthRatingsCountSince, (DateTimeOffset?)null),
                    ct);
                await HealthDataRemoval.RemoveAllAsync(db, userId, ct);
            }

            var since = await ReadOptInAsync(db, userId, ct);
            await transaction.CommitAsync(ct);
            return since;
        }
    }

    public async Task<bool> SetRatingsCountAsync(bool enabled, CancellationToken ct = default)
    {
        // The yes is the person's own, not a program's. Taking it back always works.
        if (enabled)
        {
            ApiKeySessionGuard.EnsureNotApiKeySession(apiKeySession);
        }

        var (db, userId) = await OpenAsync();
        await using (db)
        {
            // One statement: an opt-out beside it either comes first, and nothing is allowed, or clears it again.
            DateTimeOffset? now = clock.GetUtcNow();
            return await db.Users.Where(u => u.Id == userId && u.HealthSyncSince != null)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(u => u.HealthRatingsCountSince, u => enabled ? u.HealthRatingsCountSince ?? now : null), ct) > 0;
        }
    }

    private static Task<DateTimeOffset?> ReadOptInAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct) =>
        db.Users.Where(u => u.Id == userId).Select(u => u.HealthSyncSince).SingleAsync(ct);

    /// <summary>Locks the caller's row until the transaction ends; false when they have not opted in.</summary>
    private static async Task<bool> LockOptedInAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct) =>
        await db.Users.Where(u => u.Id == userId && u.HealthSyncSince != null)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.HealthSyncSince, u => u.HealthSyncSince), ct) > 0;

    private async Task<(BlocwerkDbContext Db, Guid UserId)> OpenAsync()
    {
        if (kiosk is { IsKiosk: true })
        {
            throw new InvalidOperationException("Apple Health data is managed from your own device, not from a wall tablet.");
        }

        var user = await currentUser.GetCurrentUserAsync();
        var db = await dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        return (db, user.Id);
    }
}
