// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.Apns;

/// <summary>
/// Stores and removes the companion app's Apple push token, one row per device key. Registering again with the same key
/// replaces the token (Apple rotates them); a token already held by another key moves to the caller (a phone signed in
/// again, or handed to someone else). Works whether or not an APNs key is configured.
/// </summary>
public sealed class ApnsDeviceRegistry
{
    private readonly IDbContextFactory<BlocwerkDbContext> dbContextFactory;

    public ApnsDeviceRegistry(RootDbContextFactory dbContextFactory)
    {
        this.dbContextFactory = dbContextFactory;
    }

    /// <summary>
    /// Saves the token for the caller's device key. False when token or instance address is not valid. Retries once after
    /// losing a unique-index race; a second loss throws <see cref="DbUpdateException"/> (the controller answers 409); any other failed save propagates.
    /// </summary>
    public async Task<bool> RegisterAsync(
        Guid userId, Guid apiKeyId, string? token, ApnsEnvironment environment, string? instanceUrl, CancellationToken ct)
    {
        if (ApnsTokenRules.Normalize(token) is not { } normalized || !ApnsTokenRules.IsValidInstanceUrl(instanceUrl))
        {
            return false;
        }

        try
        {
            await SaveAsync(userId, apiKeyId, normalized, environment, instanceUrl, ct);
        }
        catch (DbUpdateException ex) when (DatabaseErrors.IsUniqueViolation(ex))
        {
            // A concurrent registration of the same key with another token won the unique index: apply this one over it.
            await SaveAsync(userId, apiKeyId, normalized, environment, instanceUrl, ct);
        }

        return true;
    }

    /// <summary>Removes the token of the caller's device key; none is a no-op.</summary>
    public async Task UnregisterAsync(Guid apiKeyId, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        await db.ApnsDevices.Where(d => d.ApiKeyId == apiKeyId).ExecuteDeleteAsync(ct);
    }

    private async Task SaveAsync(
        Guid userId, Guid apiKeyId, string token, ApnsEnvironment environment, string? instanceUrl, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);

        // Registrations of the same token take turns: the second moves the first one's token, instead of being refused.
        await using var held = await LimitLock.HoldNameAsync(db, $"push-address:{token}", ct);
        await db.ApnsDevices.Where(d => d.Token == token && d.ApiKeyId != apiKeyId).ExecuteDeleteAsync(ct);

        var now = DateTime.UtcNow;
        var row = await db.ApnsDevices.FirstOrDefaultAsync(d => d.ApiKeyId == apiKeyId, ct);
        if (row is null)
        {
            row = new ApnsDevice { UserId = userId, ApiKeyId = apiKeyId, Token = token, CreatedAtUtc = now };
            db.ApnsDevices.Add(row);
        }

        row.UserId = userId;
        row.Token = token;
        row.Environment = environment;
        row.InstanceUrl = string.IsNullOrWhiteSpace(instanceUrl) ? null : instanceUrl.Trim();
        row.LastSeenUtc = now;
        await db.SaveChangesAsync(ct);
        await held.CommitAsync(ct);
    }
}
