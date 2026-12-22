// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>The permission of a personal key to log climbs (<see cref="Entities.ApiKey.AllowLogging"/>).</summary>
public partial class ApiKeyService
{
    /// <inheritdoc />
    public async Task SetLoggingAsync(Guid apiKeyId, Guid actingUserId, bool allowed, CancellationToken ct = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        db.CurrentUserId = Guid.Empty;

        var key = await db.ApiKeys.IgnoreQueryFilters().FirstOrDefaultAsync(k => k.Id == apiKeyId, ct)
            ?? throw new InvalidOperationException("API key not found");
        if (key.UserId != actingUserId)
        {
            throw new UnauthorizedAccessException($"User {actingUserId} may not change API key {apiKeyId}.");
        }

        if (key.Scope != ApiKeyScope.User || key.IsDevice || key.RevokedAt is not null)
        {
            throw new InvalidOperationException("Only a personal key in use can be allowed to log climbs.");
        }

        if (key.AllowLogging == allowed)
        {
            return;
        }

        key.AllowLogging = allowed;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("API key {ApiKeyId} logging set to {State} by {UserId}", apiKeyId, allowed, actingUserId);
    }
}
