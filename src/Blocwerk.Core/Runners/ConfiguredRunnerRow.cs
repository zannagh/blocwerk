// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Runners;

/// <summary>
/// The one row of a runner scope that the deployment's configuration manages (<see cref="RunnerScope.Instance"/>,
/// <see cref="RunnerScope.Deployment"/>): no owner, created or re-keyed at start, revoked when the configuration has no key.
/// Only the key's hash is ever stored.
/// </summary>
public static class ConfiguredRunnerRow
{
    /// <summary>Creates or re-keys (and un-revokes) the row of <paramref name="scope"/>; returns it, saved.</summary>
    public static async Task<GpuRunner> KeyAsync(
        BlocwerkDbContext db, RunnerScope scope, string name, string keyPrefix, string hash, CancellationToken ct)
    {
        var row = await db.GpuRunners.FirstOrDefaultAsync(r => r.Scope == scope, ct);
        if (row is null)
        {
            row = new GpuRunner { Name = name, Scope = scope, KeyHash = hash, KeyPrefix = keyPrefix };
            db.GpuRunners.Add(row);
        }

        row.Name = name;
        row.KeyHash = hash;
        row.RevokedAt = null;
        await db.SaveChangesAsync(ct);
        return row;
    }

    /// <summary>
    /// Revokes the row of <paramref name="scope"/> when it is active; with <paramref name="forgetKey"/> its hash is also replaced
    /// by one of a random value, so the old key is free for another row. Returns the row's id and whether it was revoked now
    /// (false: it already was), or null when there is no row.
    /// </summary>
    public static async Task<(Guid Id, bool RevokedNow)?> RevokeAsync(
        BlocwerkDbContext db, RunnerScope scope, bool forgetKey, CancellationToken ct)
    {
        var row = await db.GpuRunners.FirstOrDefaultAsync(r => r.Scope == scope, ct);
        if (row is null)
        {
            return null;
        }

        var revokedNow = row.RevokedAt is null;
        row.RevokedAt ??= DateTimeOffset.UtcNow;
        if (forgetKey)
        {
            row.KeyHash = GpuRunnerTokens.Hash(GpuRunnerTokens.Create().Token);
        }

        await db.SaveChangesAsync(ct);
        return (row.Id, revokedNow);
    }
}
